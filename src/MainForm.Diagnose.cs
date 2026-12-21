using System;
using System.Collections.Generic;
using System.Drawing;
using System.Globalization;
using System.Net;
using System.Net.NetworkInformation;
using System.Net.Sockets;
using System.Text.RegularExpressions;
using System.Threading;
using System.Windows.Forms;

namespace ModbusScanner
{
    // U1 (1.13): „De ce nu merge?” – din eroarea rândului și din ce răspunde în jur, cauzele probabile,
    // cea mai probabilă prima, fiecare cu butonul care o verifică sau o rezolvă.
    enum DiagAct { None, ScanDevices, RaiseTimeout, TryVariants, ScanRegisters, LineTest, UseFc16, EditRow, RefreshPorts, OpenTraffic, Reconnect, SmallerBlock, TcpPort }

    class DiagItem
    {
        public string Title, Detail, Button; public DiagAct Act; public int Arg;
        public DiagItem(string title, string detail, DiagAct act = DiagAct.None, string button = null, int arg = 0) { Title = title; Detail = detail; Act = act; Button = button; Arg = arg; }
    }

    // tot ce știe programul în momentul întrebării; separat de interfață, ca regulile să poată fi testate
    class DiagFacts
    {
        public string Error = "";
        public ConnSettings Conn;
        public int Slave = 1; public Area Area = Area.HoldingRegister; public int Address;
        public bool SameIdOk;      // alte rânduri de pe același ID răspund
        public bool OtherIdsOk;    // alte ID-uri răspund
        public bool RowWorked;     // rândul a avut cândva o valoare bună
        public int MaxOkMs;        // cel mai lent răspuns bun
        public int TimeoutPercent; // cât din cererile către acest ID dau timeout
        public string Host = "";   // la erori de conectare
        public string LocalNet;    // null = PC-ul e în rețeaua aparatului; altfel adresele PC-ului
    }

    static class Diagnosis
    {
        static readonly Regex Exc = new Regex(@"xcepți[ea] ([0-9A-F]{2})\b");

        public static int ExceptionCode(string err)
        {
            var m = Exc.Match(err ?? "");
            return m.Success ? int.Parse(m.Groups[1].Value, NumberStyles.HexNumber, CultureInfo.InvariantCulture) : 0;
        }

        // erori la citirea unui rând
        public static List<DiagItem> Row(DiagFacts f)
        {
            var l = new List<DiagItem>();
            var e = f.Error ?? "";
            bool serial = f.Conn == null || f.Conn.Type == Conn.Rtu, tcp = f.Conn != null && f.Conn.Type == Conn.Tcp;
            int to = f.Conn != null ? f.Conn.Timeout : 1000;
            int code = ExceptionCode(e);
            var note = Ui.SlaveIdNote(f.Slave, f.Conn != null ? f.Conn.Type : Conn.Rtu);

            if (code == 2)
            {
                l.Add(new DiagItem("Registrul nu există la adresa " + f.Address, "Aparatul răspunde, deci legătura e bună. De multe ori adresa din manual e cu 1 mai mare (notația 40001) sau registrul e în altă zonă (3x în loc de 4x).", DiagAct.TryVariants, "Încearcă adresele vecine"));
                l.Add(new DiagItem("Nu știi adresa exactă", "Caută registrele care răspund în jurul ei.", DiagAct.ScanRegisters, "Caută registre"));
                return l;
            }
            if (code == 1)
            {
                l.Add(new DiagItem("Aparatul nu are zona " + AreaInfo.Short(f.Area), "Nu acceptă funcția de citire FC0" + (int)f.Area + ". Multe contoare au valorile doar în Input registers (3x) sau doar în Holding (4x).", DiagAct.TryVariants, "Încearcă cealaltă zonă"));
                return l;
            }
            if (code == 3)
            {
                l.Add(new DiagItem("Prea multe registre într-o cerere", "Unele aparate acceptă doar 16, 32 sau 64 de registre o dată.", DiagAct.SmallerBlock, "Pune maxim 32", 32));
                l.Add(new DiagItem("Valoarea pe 32 de biți e tăiată", "Unele aparate cer adresa pară sau exact lungimea din manual.", DiagAct.TryVariants, "Încearcă adresele vecine"));
                return l;
            }
            if (code == 10 || code == 11)
            {
                l.Add(new DiagItem("Gateway-ul merge, dar aparatul din spatele lui nu răspunde", "Verifică ID-ul " + f.Slave + ", viteza și paritatea setate în gateway și firele A / B până la aparat.", DiagAct.ScanDevices, "Caută ID-urile"));
                return l;
            }
            if (code == 4 || code == 5 || code == 6)
            {
                l.Add(new DiagItem(code == 4 ? "Aparatul a avut o eroare internă" : "Aparatul e ocupat", "A primit cererea, dar nu poate da valoarea acum. Verifică dacă funcția respectivă e activă în aparat și citește mai rar.", DiagAct.TryVariants, "Încearcă adresele vecine"));
                return l;
            }
            if (e.Contains("deconectat") || e.Contains("nu mai există") || e.Contains("Legătura s-a pierdut") || e.Contains("Conexiunea s-a închis"))
            {
                l.Add(new DiagItem("Legătura a căzut", serial ? "Adaptorul USB a fost scos sau driverul s-a oprit. Bagă-l din nou: programul reia singur citirea." : "Aparatul sau gateway-ul a închis conexiunea. Poate a repornit sau acceptă o singură conexiune, iar alt program e deja conectat.", DiagAct.Reconnect, "Reconectează acum"));
                return l;
            }
            if (e.Contains("Antet Modbus TCP invalid"))
            {
                l.Add(new DiagItem("Aparatul nu vorbește Modbus TCP pe portul acesta", "Probabil e un gateway care trimite cadre RTU: alege „RTU over TCP” la Tip, în bara Conexiune."));
                return l;
            }
            if (e.Contains("Răspuns de la ID"))
            {
                l.Add(new DiagItem("A răspuns alt aparat", "Pe linie mai e un master sau două aparate au setări amestecate. Deconectează celălalt master sau verifică ID-urile.", DiagAct.OpenTraffic, "Vezi traficul"));
                return l;
            }
            if (e.Contains("CRC") || e.Contains("incomplet"))
            {
                if (f.RowWorked || f.SameIdOk || f.OtherIdsOk)
                    l.Add(new DiagItem("Perturbații pe linie", "Uneori merge, alteori vine stricat: cablu lung sau lângă forță, terminator lipsă, masă comună lipsă.", DiagAct.LineTest, "Măsoară linia"));
                else
                    l.Add(new DiagItem("Viteză sau paritate greșite", "Vine ceva de la aparat, dar nu se înțelege.", DiagAct.ScanDevices, "Caută setările"));
                l.Add(new DiagItem("Două aparate cu același ID", "Răspund amândouă deodată și cadrele se amestecă. Deconectează-le pe rând."));
                if (f.Conn == null || f.Conn.Gap < 20) l.Add(new DiagItem("Pauză prea mică între cereri", "Unele adaptoare USB rup cadrele. Pune „Pauză ms” la 20–50 în bara Conexiune."));
                return l;
            }
            // timeout / nu răspunde
            if (note != null && note.StartsWith("⚠")) l.Add(new DiagItem("ID-ul " + f.Slave + " nu e pentru citiri", note.Substring(2), DiagAct.EditRow, "Schimbă ID-ul"));
            if (f.SameIdOk)
            {
                // alte rânduri de pe același ID merg: aparatul e bun
                l.Add(new DiagItem("Aparatul tace la adresa aceasta", "Alte rânduri de la ID " + f.Slave + " răspund. Unele aparate nu dau excepție la o adresă care nu există, ci nu răspund deloc.", DiagAct.TryVariants, "Încearcă adresele vecine"));
                if (f.MaxOkMs > to * 0.6) l.Add(Raise(f, to));
                else l.Add(new DiagItem("Răspunsuri pierdute pe linie", "Dacă rândul merge uneori, măsoară linia.", DiagAct.LineTest, "Măsoară linia"));
                return l;
            }
            if (f.RowWorked)
                l.Add(new DiagItem("Aparatul s-a oprit sau s-a întrerupt legătura cu el", "Până acum răspundea. Verifică alimentarea, bornele și cablul spre ID " + f.Slave + (f.OtherIdsOk ? "; restul liniei merge." : ".")));
            if (f.OtherIdsOk)
            {
                if (!f.RowWorked)
                {
                    l.Add(new DiagItem("ID-ul " + f.Slave + " nu e pe linie", "Alte aparate răspund cu aceleași setări, deci conexiunea e bună. Verifică ID-ul din meniul aparatului și alimentarea lui.", DiagAct.ScanDevices, "Caută ID-urile"));
                    if (serial) l.Add(new DiagItem("Aparatul are altă viteză sau paritate decât restul", "Toate aparatele de pe aceeași linie trebuie să aibă aceleași setări.", DiagAct.ScanDevices, "Caută setările"));
                }
                if (f.MaxOkMs > to * 0.6) l.Add(Raise(f, to));
                return l;
            }
            if (serial)
            {
                l.Add(new DiagItem("Setări diferite de ale aparatului", "Viteza, paritatea sau ID-ul nu se potrivesc. Căutarea le încearcă pe rând.", DiagAct.ScanDevices, "Caută setările"));
                l.Add(new DiagItem("Firele A și B inversate", "Cea mai frecventă greșeală de cablare: inversează-le la adaptor. Nu se strică nimic. Unii producători notează A / B invers."));
                l.Add(new DiagItem("Aparat nealimentat sau comunicația oprită în meniul lui", "Uită-te dacă LED-ul de comunicație clipește când citești. Dacă nu clipește, cererea nu ajunge la el."));
                if (f.Conn != null) l.Add(new DiagItem("Port COM greșit", "Acum e ales " + f.Conn.Port + ". Scoate adaptorul și bagă-l la loc: portul nou apare și se alege singur.", DiagAct.RefreshPorts, "Reîncarcă porturile"));
            }
            else
            {
                l.Add(new DiagItem("ID greșit", "Conexiunea la " + (f.Conn != null ? f.Conn.Host : "aparat") + " s-a făcut, dar nimeni nu răspunde la ID " + f.Slave + "." + (tcp ? " La aparatele conectate direct, încearcă 1, 0 sau 255." : ""), DiagAct.ScanDevices, "Caută ID-urile"));
                if (tcp) l.Add(new DiagItem("E un gateway cu cadre RTU", "Dacă în mijloc e un convertor serial-Ethernet, alege „RTU over TCP” la Tip."));
                else l.Add(new DiagItem("E un aparat Modbus TCP obișnuit", "Dacă nu e un convertor serial, alege „Modbus TCP” la Tip."));
                l.Add(new DiagItem("Setările seriale din gateway", "Viteza și paritatea din gateway trebuie să fie ca ale aparatelor din spatele lui."));
            }
            l.Add(Raise(f, to));
            return l;
        }

        static DiagItem Raise(DiagFacts f, int to)
        {
            int want = Math.Min(10000, Math.Max(to * 2, f.MaxOkMs > 0 ? (int)Math.Ceiling(f.MaxOkMs * 3 / 100.0) * 100 : 1000));
            return new DiagItem("Timeout prea mic", "Acum aștept " + to + " ms." + (f.MaxOkMs > 0 ? " Cel mai lent răspuns bun a durat " + f.MaxOkMs + " ms." : " Prin gateway sau la 1200–4800 baud poate dura mai mult."), DiagAct.RaiseTimeout, "Pune " + want + " ms", want);
        }

        // erori la conectare
        public static List<DiagItem> Connect(DiagFacts f, bool portBusy)
        {
            var l = new List<DiagItem>();
            var c = f.Conn;
            if (c.Type == Conn.Rtu)
            {
                if (portBusy) l.Add(new DiagItem(c.Port + " e folosit de alt program", "Închide celălalt program (softul aparatului, CAS Modbus Scanner, un PLC în online). Un port COM poate fi deschis o singură dată.", DiagAct.Reconnect, "Încearcă din nou"));
                else
                {
                    l.Add(new DiagItem(c.Port + " nu există acum", "Adaptorul e scos, a primit alt număr sau îi lipsește driverul (CH340, FTDI, CP210x).", DiagAct.RefreshPorts, "Reîncarcă porturile"));
                    l.Add(new DiagItem("Adaptorul s-a blocat", "Scoate-l din USB, așteaptă câteva secunde și bagă-l la loc."));
                }
                return l;
            }
            bool refused = Regex.IsMatch(f.Error ?? "", "refuz|refused|actively", RegexOptions.IgnoreCase);
            if (refused)
            {
                l.Add(new DiagItem("Portul " + c.TcpPort + " e închis", "La " + c.Host + " există ceva, dar nu ascultă pe portul acesta. " + (c.TcpPort != 502 ? "Modbus TCP folosește de obicei 502." : "Verifică dacă Modbus TCP e activat în aparat. La gateway-uri portul e des 4001, 8899 sau 26."),
                    c.TcpPort != 502 ? DiagAct.TcpPort : DiagAct.None, c.TcpPort != 502 ? "Încearcă portul 502" : null, 502));
                return l;
            }
            if (f.LocalNet != null)
                l.Add(new DiagItem("PC-ul e în altă rețea", "Aparatul are " + c.Host + ", iar PC-ul are " + f.LocalNet + ". Pune-i PC-ului o adresă din aceeași rețea (primele trei numere la fel) sau verifică routerul / VPN-ul."));
            l.Add(new DiagItem("IP greșit sau aparat oprit", "La " + c.Host + " nu răspunde nimeni. Verifică IP-ul în meniul aparatului, cablul și LED-ul de la mufa de rețea.", DiagAct.ScanDevices, "Caută în rețea"));
            l.Add(new DiagItem("Un firewall blochează portul " + c.TcpPort, "Mai ales prin VPN sau între rețele diferite. Întreabă cine administrează rețeaua."));
            return l;
        }

        // null dacă PC-ul are o adresă în aceeași rețea /24 cu host (sau host nu e un IP); altfel adresele PC-ului
        public static string OtherNetwork(string host, IList<string> local)
        {
            IPAddress ip;
            if (!IPAddress.TryParse(host ?? "", out ip) || ip.AddressFamily != AddressFamily.InterNetwork || local.Count == 0) return null;
            var h = ip.GetAddressBytes();
            if (h[0] == 127) return null;
            foreach (var s in local)
            {
                var b = IPAddress.Parse(s).GetAddressBytes();
                if (b[0] == h[0] && b[1] == h[1] && b[2] == h[2]) return null;
            }
            return string.Join(", ", new List<string>(local).ToArray());
        }

        public static List<string> LocalAddresses()
        {
            var l = new List<string>();
            try
            {
                foreach (var n in NetworkInterface.GetAllNetworkInterfaces())
                {
                    if (n.OperationalStatus != OperationalStatus.Up || n.NetworkInterfaceType == NetworkInterfaceType.Loopback) continue;
                    foreach (var a in n.GetIPProperties().UnicastAddresses)
                        if (a.Address.AddressFamily == AddressFamily.InterNetwork) l.Add(a.Address.ToString());
                }
            }
            catch { }
            return l;
        }
    }

    public partial class MainForm
    {
        Button btnWhy;
        string lastConnError; bool lastConnBusy; ConnSettings lastConnTried;

        void BuildWhyButton(Control bar)
        {
            btnWhy = new Button { Text = "De ce nu merge?", AutoSize = true, Margin = new Padding(12, 3, 3, 3), Visible = false };
            new ToolTip().SetToolTip(btnWhy, "Cauzele probabile ale erorii, cu butoane care le verifică.");
            btnWhy.Click += (s, e) => ShowWhy(null);
            bar.Controls.Add(btnWhy);
        }

        // butonul apare doar cât există o eroare de lămurit; e ultimul din bară, deci nu mută nimic
        void UpdateWhyButton()
        {
            if (btnWhy == null) return;
            bool show = FirstErrorRow() != null || (!Connected && lastConnError != null);
            if (btnWhy.Visible != show) btnWhy.Visible = show;
        }

        Tag FirstErrorRow()
        {
            lock (tagsLock) foreach (var t in tags) if (t.Error && !t.Paused) return t;
            return null;
        }

        DiagFacts FactsFor(Tag t)
        {
            var f = new DiagFacts { Error = t.Status, Conn = connSettings, Slave = t.Slave, Area = t.Area, Address = t.Address, RowWorked = t.HasValue };
            // „Nu răspunde – reîncerc la…” = rând sărit după timeout
            if (f.Conn != null) { f.Conn = f.Conn.Clone(); if (client != null) f.Conn.Timeout = client.T.Timeout; }
            lock (tagsLock)
                foreach (var o in tags)
                {
                    if (o == t || !o.HasValue || o.Error || o.Paused) continue;
                    if (o.Slave == t.Slave) f.SameIdOk = true; else f.OtherIdsOk = true;
                }
            foreach (var s in poller.GetStats())
            {
                if (s.Ok > 0) f.MaxOkMs = Math.Max(f.MaxOkMs, s.MaxMs);
                if (s.Id == t.Slave && s.Requests > 0) f.TimeoutPercent = (int)(100 * s.Timeouts / s.Requests);
            }
            return f;
        }

        // t = rândul întrebat; null = cel selectat dacă are eroare, altfel primul cu eroare, altfel conexiunea
        void ShowWhy(Tag t)
        {
            if (t == null)
            {
                var sel = SelectedTag();
                t = sel != null && sel.Error && !sel.Paused ? sel : FirstErrorRow();
            }
            if (!Connected && lastConnError != null) t = null;
            if (t == null && lastConnError == null) { Notify("Nu e nicio eroare acum.", Lv.Info, false); return; }
            WhyForm f;
            if (t != null) f = new WhyForm(this, t, t.DisplayName + ", ID " + t.Slave + ", " + AreaInfo.Short(t.Area) + " " + t.Address, t.Status, Diagnosis.Row(FactsFor(t)));
            else
            {
                var facts = new DiagFacts { Error = lastConnError, Conn = lastConnTried };
                if (lastConnTried.Type != Conn.Rtu) facts.LocalNet = Diagnosis.OtherNetwork(lastConnTried.Host, Diagnosis.LocalAddresses());
                f = new WhyForm(this, null, "Conectarea la " + lastConnTried.Describe(), lastConnError, Diagnosis.Connect(facts, lastConnBusy));
            }
            using (f) f.ShowDialog(this);
            if (f.Chosen != null) RunDiagAction(f.Chosen, t);
        }

        void RunDiagAction(DiagItem it, Tag t)
        {
            switch (it.Act)
            {
                case DiagAct.ScanDevices: tabs.SelectedIndex = 2; Notify("Alege ce să încerc și apasă Caută. La final, dublu-click pe rezultat folosește setările găsite.", Lv.Info, false); break;
                case DiagAct.ScanRegisters:
                    tabs.SelectedIndex = 3;
                    if (t != null)
                    {
                        nRsSlave.Value = Math.Max(nRsSlave.Minimum, Math.Min(nRsSlave.Maximum, t.Slave));
                        Ui.Select(cbRsArea, t.Area);
                        tbRsFrom.Text = Math.Max(0, t.Address - 100).ToString(CultureInfo.InvariantCulture);
                        tbRsTo.Text = Math.Min(65535, t.Address + 100).ToString(CultureInfo.InvariantCulture);
                    }
                    break;
                case DiagAct.LineTest: if (t != null) SelectRow(t); ShowLineTest(); break;
                case DiagAct.OpenTraffic: tabs.SelectedIndex = 4; break;
                case DiagAct.RefreshPorts: LoadPortNamesAsync(); Notify("Am reîncărcat lista de porturi COM.", Lv.Info, false); break;
                case DiagAct.SmallerBlock: nMaxRegs.Value = it.Arg; chkGroup.Checked = true; Notify("Cel mult " + it.Arg + " registre pe cerere (⚙ Citire).", Lv.Info); if (Connected && !poller.Running) ReadOnce(); break;
                case DiagAct.RaiseTimeout: nTimeout.Value = Math.Min(nTimeout.Maximum, it.Arg); ReconnectKeepReading("Timeout " + it.Arg + " ms"); break;
                case DiagAct.Reconnect: ReconnectKeepReading("Reconectare"); break;
                case DiagAct.TcpPort: nTcpPort.Value = it.Arg; ReconnectKeepReading("Portul " + it.Arg); break;
                case DiagAct.EditRow: if (t != null) { SelectRow(t); grid.Focus(); grid.CurrentCell = grid.CurrentRow.Cells[ColSlave]; grid.BeginEdit(true); } break;
            }
        }

        void SelectRow(Tag t)
        {
            tabs.SelectedIndex = 0;
            if (IsCollapsed(GroupKey(t))) { ExpandFor(new List<Tag> { t }); ApplyFilter(); }
            int i = IndexOfTag(t);
            if (i < 0 || !grid.Rows[i].Visible) return;
            grid.ClearSelection();
            grid.CurrentCell = grid.Rows[i].Cells[ColName];
            grid.Rows[i].Selected = true;
        }

        // setările noi (timeout, port) se aplică la deschiderea conexiunii; citirea ciclică continuă dacă mergea
        void ReconnectKeepReading(string what)
        {
            bool was = poller.Running;
            if (Connected) Disconnect();
            if (was) afterConnect = StartPolling;
            ToggleConnect();
            Notify(what + ": mă reconectez…", Lv.Info, false);
        }

        // ---------- „Încearcă adresele vecine” ----------

        internal class Variant { public Area Area; public int Address; public string Result; public bool Ok; }

        internal static List<Variant> VariantsFor(Area a, int addr)
        {
            var other = a == Area.HoldingRegister ? Area.InputRegister : a == Area.InputRegister ? Area.HoldingRegister : a == Area.Coil ? Area.DiscreteInput : Area.Coil;
            var l = new List<Variant>();
            foreach (var x in new[] { new { A = a, D = 0 }, new { A = a, D = -1 }, new { A = a, D = 1 }, new { A = other, D = 0 }, new { A = other, D = -1 }, new { A = other, D = 1 } })
                if (addr + x.D >= 0 && addr + x.D <= 65535) l.Add(new Variant { Area = x.A, Address = addr + x.D });
            return l;
        }

        internal static void TryVariant(ModbusClient c, Tag t, Variant v)
        {
            try
            {
                if (AreaInfo.IsBit(v.Area)) v.Result = c.ReadBits(t.Slave, v.Area, v.Address, 1)[0] ? "1 (ON)" : "0 (OFF)";
                else
                {
                    int n = Math.Min(t.Words, 65536 - v.Address);
                    var r = c.ReadRegs(t.Slave, v.Area, v.Address, n);
                    string txt = "";
                    if (n == t.Words) Codec.Decode(r, 0, t.Type, t.Order, t.Scale, out txt);
                    v.Result = "răspunde: " + txt;
                }
                v.Ok = true;
            }
            catch (Exception ex) { v.Result = ex.Message; }
        }

        void UseVariant(Tag t, Variant v)
        {
            PushUndo("Adresă găsită – " + t.DisplayName);
            t.Area = v.Area; t.Address = v.Address;
            t.ResetRuntime();
            RebuildKeepSelection(new List<Tag> { t });
            Notify(t.DisplayName + ": acum " + AreaInfo.Short(t.Area) + " " + t.Address + "  (Ctrl+Z = anulează)");
            var c = client; if (c != null && !poller.Running) ThreadPool.QueueUserWorkItem(_ => { try { poller.ReadTagsNow(new List<Tag> { t }); } catch { } });
        }

        class WhyForm : AppForm
        {
            readonly MainForm main; readonly Tag tag;
            public DiagItem Chosen;
            internal readonly ListView list; readonly TableLayoutPanel t; readonly Action refit;
            internal bool Busy;

            public WhyForm(MainForm main, Tag tag, string what, string error, List<DiagItem> items)
            {
                this.main = main; this.tag = tag;
                Text = "De ce nu merge?";
                Font = new Font("Segoe UI", 9.5f); AutoScaleMode = AutoScaleMode.Dpi;
                FormBorderStyle = FormBorderStyle.FixedDialog; StartPosition = FormStartPosition.CenterParent; ShowInTaskbar = false; MinimizeBox = MaximizeBox = false;
                t = new TableLayoutPanel { ColumnCount = 2, AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink, Padding = new Padding(16, 12, 16, 12) };
                var head = new Label { Text = what, AutoSize = true, MaximumSize = new Size(640, 0), Font = new Font("Segoe UI", 11f, FontStyle.Bold), Margin = new Padding(0, 0, 0, 2) };
                t.Controls.Add(head); t.SetColumnSpan(head, 2);
                var err = new Label { Text = error, AutoSize = true, MaximumSize = new Size(640, 0), ForeColor = Ui.Err, Margin = new Padding(0, 0, 0, 10) };
                t.Controls.Add(err); t.SetColumnSpan(err, 2);
                int n = 1;
                foreach (var it in items)
                {
                    var item = it;
                    var cell = new FlowLayoutPanel { FlowDirection = FlowDirection.TopDown, AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink, WrapContents = false, Margin = new Padding(0, 0, 12, 10) };
                    cell.Controls.Add(new Label { Text = n++ + ". " + it.Title, AutoSize = true, MaximumSize = new Size(440, 0), Font = new Font(Font, FontStyle.Bold), Margin = new Padding(0, 0, 0, 1) });
                    cell.Controls.Add(new Label { Text = it.Detail, AutoSize = true, MaximumSize = new Size(440, 0), Margin = new Padding(0) });
                    t.Controls.Add(cell);
                    if (it.Button != null)
                    {
                        var b = new Button { Text = it.Button, AutoSize = true, Margin = new Padding(0, 0, 0, 10), Anchor = AnchorStyles.Left | AnchorStyles.Top };
                        b.Click += (s, e) => { if (item.Act == DiagAct.TryVariants) RunVariants(); else { Chosen = item; DialogResult = DialogResult.OK; } };
                        t.Controls.Add(b);
                    }
                    else t.Controls.Add(new Label { Text = "", AutoSize = true });
                }
                list = new ListView { Size = new Size(620, 150), View = View.Details, FullRowSelect = true, GridLines = true, HideSelection = false, MultiSelect = false, Visible = false, Margin = new Padding(0, 0, 0, 8) };
                list.Columns.Add("Zonă", 80); list.Columns.Add("Adresă", 80); list.Columns.Add("Rezultat (dublu-click = folosește adresa)", 440);
                list.DoubleClick += (s, e) =>
                {
                    var v = list.SelectedItems.Count == 1 ? list.SelectedItems[0].Tag as Variant : null;
                    if (v == null || !v.Ok) return;
                    main.UseVariant(tag, v); DialogResult = DialogResult.OK;
                };
                t.Controls.Add(list); t.SetColumnSpan(list, 2);
                var bClose = new Button { Text = "Închide", AutoSize = true, DialogResult = DialogResult.Cancel, Anchor = AnchorStyles.Right };
                t.Controls.Add(bClose); t.SetColumnSpan(bClose, 2);
                CancelButton = bClose;
                Controls.Add(t);
                refit = Ui.Fit(this, t);
            }

            internal void RunVariants()
            {
                var c = main.client;
                if (Busy) return;
                list.Visible = true; refit();
                list.Items.Clear();
                if (c == null) { list.Items.Add(new ListViewItem(new[] { "", "", "Conectează-te întâi." })); return; }
                Busy = true;
                var vs = VariantsFor(tag.Area, tag.Address);
                ThreadPool.QueueUserWorkItem(_ =>
                {
                    foreach (var v in vs)
                    {
                        TryVariant(c, tag, v);
                        var vv = v;
                        try { BeginInvoke((Action)(() => list.Items.Add(new ListViewItem(new[] { AreaInfo.Short(vv.Area), vv.Address.ToString(CultureInfo.InvariantCulture), vv.Result }) { Tag = vv, ForeColor = vv.Ok ? Ui.Ok : Ui.Muted }))); } catch { break; }
                    }
                    try { BeginInvoke((Action)(() => Busy = false)); } catch { Busy = false; }
                });
            }
        }
    }
}
