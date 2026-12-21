using System;
using System.Collections.Generic;
using System.Drawing;
using System.Globalization;
using System.Threading;
using System.Windows.Forms;

namespace ModbusScanner
{
    // Bară de butoane care trece pe rândul următor când nu încape (FlowLayoutPanel cu WrapContents).
    // Pe Windows, TableLayoutPanel îl măsoară uneori cu o lățime aproape 0: fiecare control ar sta pe rândul lui,
    // iar rândul AutoSize rămâne mult prea înalt (spațiu gol mare deasupra / dedesubt, diferit de la un tab la altul).
    // Aici înălțimea se calculează mereu pentru lățimea reală pe care o va avea bara.
    class WrapFlow : FlowLayoutPanel
    {
        int lastW = -1;
        bool relayoutQueued;

        public WrapFlow() { AutoSize = true; AutoSizeMode = AutoSizeMode.GrowAndShrink; WrapContents = true; }

        // lățimea celulei în care stă bara (fără marginile ei)
        internal int AvailableWidth(Size proposed)
        {
            int w = 0;
            var p = Parent;
            if (p != null)
            {
                var tl = p as TableLayoutPanel;
                if (tl != null && tl.ColumnCount > 1)
                {
                    var ws = tl.GetColumnWidths();
                    var pos = tl.GetPositionFromControl(this);
                    int span = Math.Max(1, tl.GetColumnSpan(this));
                    if (pos.Column >= 0) for (int i = pos.Column; i < Math.Min(ws.Length, pos.Column + span); i++) w += ws[i];
                }
                else w = p.DisplayRectangle.Width;
                w -= Margin.Horizontal;
            }
            if (w < 40) w = proposed.Width > 40 && proposed.Width < 30000 ? proposed.Width : (Width > 40 ? Width : 30000);
            return w;
        }

        public override Size GetPreferredSize(Size proposedSize)
        {
            int w = AvailableWidth(proposedSize);
            var s = base.GetPreferredSize(new Size(w, 0));
            return new Size(Math.Min(s.Width, w), s.Height);
        }

        // lățimea s-a schimbat (fereastră mărită / micșorată): dacă bara are acum alt număr de rânduri,
        // părinții își refac așezarea, ca rândul lor să aibă exact înălțimea barei
        protected override void OnSizeChanged(EventArgs e)
        {
            base.OnSizeChanged(e);
            if (Width == lastW || Width <= 0) return;
            lastW = Width;
            int h = base.GetPreferredSize(new Size(Width, 0)).Height;
            if (h == Height || relayoutQueued || !IsHandleCreated) return;
            relayoutQueued = true;
            BeginInvoke((Action)(() =>
            {
                relayoutQueued = false;
                for (var c = Parent; c != null; c = c.Parent) { c.PerformLayout(); if (c is Form) break; }
            }));
        }
    }

    class Item<T>
    {
        public T Value; public string Text;
        public Item(T v, string t) { Value = v; Text = t; }
        public override string ToString() { return Text; }
    }

    static class Ui
    {
        // culorile de text: gândite pentru fundal alb, mai deschise la tema închisă
        public static Color Accent { get { return Theme.Fore(Theme.CyanText); } }
        public static Color Err { get { return Theme.Fore(Theme.BrandRed); } }
        public static Color Ok { get { return Theme.Fore(Theme.GreenText); } }
        public static Color Muted { get { return Theme.Muted; } }

        public static ComboBox Combo(int width)
        {
            return new ComboBox { DropDownStyle = ComboBoxStyle.DropDownList, Width = width };
        }

        public static ComboBox AreaCombo(bool writableOnly)
        {
            var c = Combo(190);
            foreach (var a in AreaInfo.All)
                if (!writableOnly || AreaInfo.Writable(a)) c.Items.Add(new Item<Area>(a, AreaInfo.Name(a)));
            c.SelectedIndex = 0;
            return c;
        }

        public static ComboBox TypeCombo()
        {
            var c = Combo(110);
            foreach (var t in Codec.RegisterTypes) c.Items.Add(new Item<DataType>(t, Codec.Name(t)));
            c.SelectedIndex = 0;
            return c;
        }

        public static ComboBox OrderCombo()
        {
            var c = Combo(160);
            foreach (WordOrder o in Enum.GetValues(typeof(WordOrder))) c.Items.Add(new Item<WordOrder>(o, Codec.OrderText(o)));
            c.SelectedIndex = 0;
            return c;
        }

        // reface lista de ordini după tip (16 biți: AB / BA), păstrând alegerea dacă se poate
        public static void FillOrders(ComboBox c, DataType t)
        {
            WordOrder cur = c.SelectedItem is Item<WordOrder> ? ((Item<WordOrder>)c.SelectedItem).Value : WordOrder.ABCD;
            cur = Codec.Normalize(t, cur);
            c.BeginUpdate();
            c.Items.Clear();
            foreach (var o in Codec.OrdersFor(t)) c.Items.Add(new Item<WordOrder>(o, Codec.OrderDescription(t, o)));
            c.EndUpdate();
            Select(c, cur);
            if (c.SelectedIndex < 0 && c.Items.Count > 0) c.SelectedIndex = 0;
        }

        public static void Select<T>(ComboBox c, T v)
        {
            for (int i = 0; i < c.Items.Count; i++)
            {
                var it = c.Items[i] as Item<T>;
                if (it != null && EqualityComparer<T>.Default.Equals(it.Value, v)) { c.SelectedIndex = i; return; }
            }
        }

        public static T Get<T>(ComboBox c) { return ((Item<T>)c.SelectedItem).Value; }

        public static bool ParseAddr(string s, out int v)
        {
            s = (s ?? "").Trim();
            bool ok = s.StartsWith("0x", StringComparison.OrdinalIgnoreCase)
                ? int.TryParse(s.Substring(2), NumberStyles.HexNumber, CultureInfo.InvariantCulture, out v)
                : int.TryParse(s, NumberStyles.None, CultureInfo.InvariantCulture, out v);
            return ok && v >= 0 && v <= 65535;
        }

        // notația clasică: 4x HR adresa 0 = 40001; peste 9999 → 6 cifre (410000)
        public static string Modicon(Area a, int addr)
        {
            int pre = a == Area.Coil ? 0 : a == Area.DiscreteInput ? 1 : a == Area.InputRegister ? 3 : 4;
            int n = addr + 1;
            return pre.ToString(CultureInfo.InvariantCulture) + (n <= 9999 ? n.ToString("D4", CultureInfo.InvariantCulture) : n.ToString("D5", CultureInfo.InvariantCulture));
        }

        // „40001”, „400001”, „4x0001”, „4:1” → zonă + adresă 0-based
        public static bool TryParseModicon(string s, out Area area, out int addr)
        {
            area = Area.HoldingRegister; addr = 0;
            s = (s ?? "").Trim().Replace(" ", "");
            if (s.Length < 2) return false;
            char p = s[0];
            string num;
            if (s.Length >= 3 && (s[1] == 'x' || s[1] == 'X' || s[1] == ':')) num = s.Substring(2);
            else if (s.Length == 5 || s.Length == 6) num = s.Substring(1);
            else return false;
            switch (p)
            {
                case '0': area = Area.Coil; break;
                case '1': area = Area.DiscreteInput; break;
                case '3': area = Area.InputRegister; break;
                case '4': area = Area.HoldingRegister; break;
                default: return false;
            }
            int n;
            if (!int.TryParse(num, NumberStyles.None, CultureInfo.InvariantCulture, out n) || n < 1 || n > 65536) return false;
            addr = n - 1;
            return true;
        }

        public static TableLayoutPanel Form2Col()
        {
            var t = new TableLayoutPanel { ColumnCount = 2, AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink, Dock = DockStyle.None, Location = Point.Empty, Padding = new Padding(12) };
            t.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
            t.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
            return t;
        }

        // Form.AutoSize cu panouri docate se comporta diferit pe Windows: calculam noi marimea ferestrei
        public static Action Fit(Form f, TableLayoutPanel t)
        {
            f.AutoSize = false;
            Action refit = () =>
            {
                t.PerformLayout();
                var sz = t.GetPreferredSize(Size.Empty);
                f.ClientSize = new Size(Math.Max(sz.Width, 280), Math.Max(sz.Height, 120));
            };
            f.Load += (s, e) => refit();
            return refit;
        }

        public static void Row(TableLayoutPanel t, string label, Control c)
        {
            t.Controls.Add(new Label { Text = label, AutoSize = true, Margin = new Padding(0, 6, 12, 0) });
            c.Margin = new Padding(0, 2, 0, 4);
            t.Controls.Add(c);
        }

        public static Color Warn { get { return Theme.Fore(Color.FromArgb(196, 98, 0)); } }

        // „1 registru”, „12 registre”, „40 de registre”, „101 registre”
        public static string Count(int n, string one, string many)
        {
            if (n == 1) return "1 " + one;
            int r = n % 100;
            return n + (n >= 20 && (r == 0 || r >= 20) ? " de " : " ") + many;
        }

        // Întrebare cu butoane care spun acțiunea („Înlocuiește / Adaugă / Anulează”), nu Da / Nu.
        // Întoarce indicele butonului apăsat. Ultimul buton e „Anulează”: răspunde și la Esc și la închiderea ferestrei.
        public static int Ask(IWin32Window owner, string title, string text, string note, int defaultButton, params string[] buttons)
        {
            using (var f = new AppForm())
            {
                f.Text = title;
                f.Font = new Font("Segoe UI", 9.5f);
                f.AutoScaleMode = AutoScaleMode.Dpi;
                f.FormBorderStyle = FormBorderStyle.FixedDialog; f.MaximizeBox = false; f.MinimizeBox = false; f.ShowInTaskbar = false;
                f.StartPosition = owner != null ? FormStartPosition.CenterParent : FormStartPosition.CenterScreen;
                var t = new TableLayoutPanel { ColumnCount = 1, AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink, Padding = new Padding(16, 14, 16, 12) };
                t.Controls.Add(new Label { Text = text, AutoSize = true, MaximumSize = new Size(440, 0), Margin = new Padding(0, 0, 0, 6) });
                if (!string.IsNullOrEmpty(note))
                    t.Controls.Add(new Label { Text = note, AutoSize = true, ForeColor = Muted, MaximumSize = new Size(440, 0), Margin = new Padding(0, 0, 0, 6) });
                var row = new FlowLayoutPanel { FlowDirection = FlowDirection.RightToLeft, AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink, WrapContents = false, Anchor = AnchorStyles.Right, Margin = new Padding(0, 8, 0, 0) };
                int result = -1;
                for (int i = buttons.Length - 1; i >= 0; i--)
                {
                    int idx = i;
                    var b = new Button { Text = buttons[i], AutoSize = true, MinimumSize = new Size(88, 0), Margin = new Padding(6, 0, 0, 0) };
                    b.Click += (s, e) => { result = idx; f.DialogResult = DialogResult.OK; };
                    row.Controls.Add(b);
                    if (i == buttons.Length - 1) f.CancelButton = b;
                    if (i == defaultButton) { f.AcceptButton = b; f.Shown += (s, e) => b.Focus(); }
                }
                t.Controls.Add(row);
                f.Controls.Add(t);
                Fit(f, t);
                var r = owner != null ? f.ShowDialog(owner) : f.ShowDialog();
                return r == DialogResult.OK && result >= 0 ? result : buttons.Length - 1;
            }
        }

        // C4: fereastra mică de tip „scrie o valoare”, aceeași peste tot. validate întoarce textul erorii sau null;
        // cu o eroare fereastra rămâne deschisă și spune ce valoare e corectă. null = Anulează.
        public static string Prompt(IWin32Window owner, string title, string text, string value, Func<string, string> validate = null)
        {
            using (var f = new AppForm())
            {
                f.Text = title;
                f.Font = new Font("Segoe UI", 9.5f);
                f.AutoScaleMode = AutoScaleMode.Dpi;
                f.FormBorderStyle = FormBorderStyle.FixedDialog; f.MaximizeBox = false; f.MinimizeBox = false; f.ShowInTaskbar = false;
                f.StartPosition = owner != null ? FormStartPosition.CenterParent : FormStartPosition.CenterScreen;
                var t = new TableLayoutPanel { ColumnCount = 1, AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink, Padding = new Padding(14, 12, 14, 10) };
                t.Controls.Add(new Label { Text = text, AutoSize = true, MaximumSize = new Size(420, 0), Margin = new Padding(0, 0, 0, 6) });
                var tb = new TextBox { Width = 340, Text = value ?? "" };
                t.Controls.Add(tb);
                var err = new Label { AutoSize = true, ForeColor = Err, MaximumSize = new Size(420, 0), Margin = new Padding(0, 4, 0, 0) };
                t.Controls.Add(err);
                var row = new FlowLayoutPanel { FlowDirection = FlowDirection.RightToLeft, AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink, WrapContents = false, Anchor = AnchorStyles.Right, Margin = new Padding(0, 6, 0, 0) };
                var no = new Button { Text = "Anulează", AutoSize = true, MinimumSize = new Size(80, 0), DialogResult = DialogResult.Cancel };
                var ok = new Button { Text = "OK", AutoSize = true, MinimumSize = new Size(80, 0) };
                row.Controls.Add(no); row.Controls.Add(ok);
                t.Controls.Add(row);
                f.Controls.Add(t);
                f.AcceptButton = ok; f.CancelButton = no;
                var refit = Fit(f, t);
                ok.Click += (s, e) =>
                {
                    var problem = validate != null ? validate(tb.Text) : null;
                    if (problem != null) { err.Text = problem; refit(); tb.Focus(); tb.SelectAll(); return; }
                    f.DialogResult = DialogResult.OK;
                };
                tb.TextChanged += (s, e) => { if (err.Text.Length > 0) { err.Text = ""; refit(); } };
                f.Shown += (s, e) => { tb.Focus(); tb.SelectAll(); };
                var r = owner != null ? f.ShowDialog(owner) : f.ShowDialog();
                return r == DialogResult.OK ? tb.Text : null;
            }
        }

        // ID-uri care nu se folosesc pentru citiri: 0 = broadcast pe RTU, 248…255 rezervate.
        // Pe Modbus TCP direct, 0 și 255 înseamnă „aparatul de la acest IP” și sunt normale.
        // Întoarce null dacă ID-ul e obișnuit; textul începe cu ⚠ (avertisment) sau ⓘ (doar informație).
        public static string SlaveIdNote(int id, Conn conn)
        {
            bool tcp = conn == Conn.Tcp;
            if (id == 0)
                return tcp ? "ⓘ ID 0: aparatul TCP direct îl acceptă de obicei; printr-un gateway spre RS485 e broadcast (fără răspuns)."
                           : "⚠ ID 0 = broadcast: aparatele execută scrierile, dar nu răspund la citiri.";
            if (id >= 248)
            {
                if (tcp && id == 255) return null;
                return tcp ? "⚠ ID 248…254 sunt rezervate: un gateway spre RS485 nu le trimite mai departe."
                           : "⚠ ID 248…255 sunt rezervate în Modbus RTU: aparatele nu răspund la ele.";
            }
            return null;
        }
    }

    // Adresa se poate scrie în trei feluri, sincronizate între ele: 0-based, Modicon (40001) sau adresă de PLC (HD0).
    class AddrSync
    {
        readonly ComboBox cArea, cModel;
        readonly TextBox tAddr, tModicon, tPlc;
        readonly Label lInfo;
        bool syncing;
        public Action<PlcModel> PlcUsed;   // ex. pune ordinea implicită a PLC-ului (Xinje = CDAB)

        public AddrSync(ComboBox area, TextBox addr, TextBox modicon, ComboBox model, TextBox plc, Label info)
        {
            cArea = area; tAddr = addr; tModicon = modicon; cModel = model; tPlc = plc; lInfo = info;
            cModel.Items.Add(new Item<int>(-1, "— fără PLC —"));
            for (int i = 0; i < Plc.Models.Count; i++) cModel.Items.Add(new Item<int>(i, Plc.Models[i].Name));
            Ui.Select(cModel, Plc.Get(PlcIndex) != null ? PlcIndex : -1);
            if (cModel.SelectedIndex < 0) cModel.SelectedIndex = 0;

            tAddr.TextChanged += (s, e) => { if (!syncing) FromAddress(); };
            cArea.SelectedIndexChanged += (s, e) => { if (!syncing) FromAddress(); };
            tModicon.TextChanged += (s, e) => { if (!syncing) FromModicon(); };
            tPlc.TextChanged += (s, e) => { if (!syncing) FromPlc(); };
            cModel.SelectedIndexChanged += (s, e) =>
            {
                PlcIndex = Ui.Get<int>(cModel);
                tPlc.Enabled = Model != null;
                if (tPlc.Text.Trim().Length > 0 && Model != null) FromPlc(); else FromAddress();
            };
            tPlc.Enabled = Model != null;
            FromAddress();
        }

        // modelul ales rămâne același în toată aplicația (și în coloana „Adresă PLC”)
        public static int PlcIndex = -1;

        PlcModel Model { get { return Plc.Get(Ui.Get<int>(cModel)); } }

        void Info(string text, bool error)
        {
            lInfo.Text = text ?? "";
            lInfo.ForeColor = error ? Ui.Err : Ui.Muted;
        }

        void FromAddress()
        {
            int addr;
            syncing = true;
            if (Ui.ParseAddr(tAddr.Text, out addr) && cArea.SelectedItem != null)
            {
                var a = Ui.Get<Area>(cArea);
                if (!tModicon.Focused) tModicon.Text = Ui.Modicon(a, addr);
                if (!tPlc.Focused) tPlc.Text = Plc.Label(Model, a, addr);
                Info("", false);
            }
            else if (tAddr.Text.Trim().Length > 0) Info("Adresă invalidă (0…65535, sau hex 0x…).", true);
            syncing = false;
        }

        void FromModicon()
        {
            var txt = tModicon.Text.Trim();
            if (txt.Length == 0) return;
            Area a; int addr;
            if (!Ui.TryParseModicon(txt, out a, out addr)) { Info("Modicon: 5 sau 6 cifre, prima e zona – 40001 = HR 0, 30001 = IR 0, 00001 = coil 0, 10001 = DI 0.", true); return; }
            if (!SelectArea(a)) return;
            syncing = true;
            tAddr.Text = addr.ToString(CultureInfo.InvariantCulture);
            tPlc.Text = Plc.Label(Model, a, addr);
            syncing = false;
            Info(txt + " → " + AreaInfo.Short(a) + " " + addr + " (0-based)", false);
        }

        void FromPlc()
        {
            var txt = tPlc.Text.Trim();
            if (txt.Length == 0) return;
            var m = Model;
            Area a; int addr; string err;
            Area? prefer = cArea.SelectedItem != null ? (Area?)Ui.Get<Area>(cArea) : null;
            if (!Plc.TryParse(m, txt, prefer, out a, out addr, out err)) { Info(err, true); return; }
            if (!SelectArea(a)) return;
            syncing = true;
            tAddr.Text = addr.ToString(CultureInfo.InvariantCulture);
            tModicon.Text = Ui.Modicon(a, addr);
            syncing = false;
            Info(txt.ToUpperInvariant() + " → " + AreaInfo.Short(a) + " " + addr + "  (0x" + addr.ToString("X4") + ", Modicon " + Ui.Modicon(a, addr) + ")", false);
            if (PlcUsed != null) PlcUsed(m);
        }

        bool SelectArea(Area a)
        {
            syncing = true;
            int before = cArea.SelectedIndex;
            Ui.Select(cArea, a);
            bool ok = cArea.SelectedItem != null && Ui.Get<Area>(cArea) == a;
            syncing = false;
            if (!ok) { Info(AreaInfo.Name(a) + " nu se poate folosi aici (doar citire).", true); return false; }
            return true;
        }

        public static FlowLayoutPanel PlcRow(out ComboBox model, out TextBox plc)
        {
            var p = new FlowLayoutPanel { AutoSize = true, WrapContents = false, Margin = new Padding(0) };
            model = Ui.Combo(200); model.DropDownWidth = 380;
            plc = new TextBox { Width = 90 };
            plc.Margin = new Padding(6, 0, 0, 0);
            p.Controls.Add(model); p.Controls.Add(plc);
            return p;
        }
    }

    // ---------------- adaugare registre ----------------
    class AddDialog : AppForm
    {
        NumericUpDown nSlave, nCount;
        TextBox tAddr, tName, tModicon, tPlc, tUnit, tScale;
        ComboBox cArea, cType, cOrder, cModel;
        Label lErr, lAddrInfo, lSlaveNote, lSum;
        public List<Tag> Result = new List<Tag>();
        // avertisment lângă Slave ID (ID 0, 248…255); null = fără (ex. în simulator, unde orice ID e permis)
        public Func<int, string> SlaveNote;

        // address / count / scale: propuse de fereastra principală (după rândul selectat, ultimul număr folosit)
        public AddDialog(int slave, Area area, DataType type, WordOrder order, int address = 0, int count = 10, double scale = 1)
        {
            Text = "Adaugă registre";
            Font = new Font("Segoe UI", 9.5f);
            AutoScaleMode = AutoScaleMode.Dpi;
            FormBorderStyle = FormBorderStyle.FixedDialog; MaximizeBox = false; MinimizeBox = false;
            StartPosition = FormStartPosition.CenterParent;

            var t = Ui.Form2Col();
            nSlave = new NumericUpDown { Minimum = 0, Maximum = 255, Value = Math.Max(0, Math.Min(255, slave)), Width = 80 };
            cArea = Ui.AreaCombo(false); Ui.Select(cArea, area);
            tAddr = new TextBox { Width = 110, Text = Math.Max(0, Math.Min(65535, address)).ToString(CultureInfo.InvariantCulture) };
            nCount = new NumericUpDown { Minimum = 1, Maximum = 2000, Value = Math.Max(1, Math.Min(2000, count)), Width = 80 };
            tScale = new TextBox { Width = 80, Text = scale == 0 || scale == 1 ? "1" : scale.ToString("R", CultureInfo.InvariantCulture) };
            cType = Ui.TypeCombo(); Ui.Select(cType, type == DataType.Bool ? DataType.Int16 : type);
            cOrder = Ui.OrderCombo(); Ui.Select(cOrder, order); cOrder.Width = 230;
            tName = new TextBox { Width = 200 };
            tUnit = new TextBox { Width = 200 };
            tModicon = new TextBox { Width = 110 };
            var plcRow = AddrSync.PlcRow(out cModel, out tPlc);
            lAddrInfo = new Label { AutoSize = false, ForeColor = Ui.Muted, Size = new Size(440, 36), Margin = new Padding(0, 0, 0, 2) };   // mărime fixă: fereastra nu sare când apare textul
            var slaveRow = new FlowLayoutPanel { AutoSize = true, WrapContents = false, Margin = new Padding(0) };
            lSlaveNote = new Label { AutoSize = false, Size = new Size(350, 34), ForeColor = Ui.Warn, Margin = new Padding(8, 0, 0, 0), TextAlign = ContentAlignment.MiddleLeft };
            slaveRow.Controls.Add(nSlave); slaveRow.Controls.Add(lSlaveNote);
            Ui.Row(t, "Slave ID:", slaveRow);
            Ui.Row(t, "Zonă:", cArea);
            Ui.Row(t, "Adresă start (0-based):", tAddr);
            Ui.Row(t, "sau Modicon (40001…):", tModicon);
            Ui.Row(t, "sau adresă PLC:", plcRow);
            t.Controls.Add(new Label { AutoSize = true }); t.Controls.Add(lAddrInfo);
            Ui.Row(t, "Câte elemente:", nCount);
            Ui.Row(t, "Tip de date:", cType);
            Ui.Row(t, "Ordine octeți:", cOrder);
            var scaleRow = new FlowLayoutPanel { AutoSize = true, WrapContents = false, Margin = new Padding(0) };
            scaleRow.Controls.Add(tScale);
            tScale.Width = 150;
            scaleRow.Controls.Add(new Label { Text = "0.1, /10 sau domeniu: 0…27648 → 0…10", AutoSize = true, ForeColor = Ui.Muted, Margin = new Padding(8, 4, 0, 0) });
            Ui.Row(t, "Scală:", scaleRow);
            Ui.Row(t, "Unitate / stări (opțional):", tUnit);
            Ui.Row(t, "Nume (opțional):", tName);
            var hint = new Label { AutoSize = true, ForeColor = Ui.Muted, MaximumSize = new Size(420, 0), Margin = new Padding(0, 6, 0, 0),
                Text = "Adresa se scrie oricum vrei: 0-based (zecimal sau 0x…), Modicon din manual (40001 = HR 0) sau direct adresa din PLC (HD0, D100, X10). Câmpurile se completează între ele. La 32/64 biți adresele cresc din 2 în 2 / 4 în 4. La unitate poți scrie și stări: „0=Oprit, 1=Pornit, 2=Avarie” – apar lângă valoare." };
            t.Controls.Add(hint); t.SetColumnSpan(hint, 2);
            lSum = new Label { AutoSize = false, Size = new Size(600, 40), ForeColor = Ui.Accent, Margin = new Padding(0, 8, 0, 0), Font = new Font(Font, FontStyle.Bold) };
            t.Controls.Add(lSum); t.SetColumnSpan(lSum, 2);
            lErr = new Label { AutoSize = true, ForeColor = Ui.Err };
            t.Controls.Add(lErr); t.SetColumnSpan(lErr, 2);

            var btns = new FlowLayoutPanel { FlowDirection = FlowDirection.RightToLeft, AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink, WrapContents = false, Anchor = AnchorStyles.Right, Margin = new Padding(0, 8, 0, 0) };
            var ok = new Button { Text = "Adaugă", AutoSize = true, DialogResult = DialogResult.None };
            var cancel = new Button { Text = "Anulează", AutoSize = true, DialogResult = DialogResult.Cancel };
            btns.Controls.Add(cancel); btns.Controls.Add(ok);
            t.Controls.Add(btns); t.SetColumnSpan(btns, 2);
            Controls.Add(t);
            Ui.Fit(this, t);
            AcceptButton = ok; CancelButton = cancel;

            EventHandler sync = (s, e) => { bool bit = AreaInfo.IsBit(Ui.Get<Area>(cArea)); cType.Enabled = !bit; cOrder.Enabled = !bit; tScale.Enabled = !bit; };
            cArea.SelectedIndexChanged += sync; sync(null, null);
            Ui.Select(cOrder, Codec.Normalize(Ui.Get<DataType>(cType), order));
            Ui.FillOrders(cOrder, Ui.Get<DataType>(cType));
            cType.SelectedIndexChanged += (s, e) => Ui.FillOrders(cOrder, Ui.Get<DataType>(cType));
            var addrSync = new AddrSync(cArea, tAddr, tModicon, cModel, tPlc, lAddrInfo);
            addrSync.PlcUsed = m => { if (!Codec.Is16(Ui.Get<DataType>(cType))) Ui.Select(cOrder, Codec.Normalize(Ui.Get<DataType>(cType), m.DefaultOrder)); };
            ok.Click += (s, e) => Build();
            EventHandler sum = (s, e) => UpdateSummary();
            tAddr.TextChanged += sum; cArea.SelectedIndexChanged += sum; cType.SelectedIndexChanged += sum; cOrder.SelectedIndexChanged += sum;
            nCount.ValueChanged += sum; tScale.TextChanged += sum; nSlave.ValueChanged += sum;
            nCount.KeyUp += (s, e) => { typedCount = true; UpdateSummary(); typedCount = false; };
            Load += sum;
            nSlave.ValueChanged += (s, e) => UpdateSlaveNote((int)nSlave.Value);
            nSlave.KeyUp += (s, e) =>
            {
                // valoarea tastată, înainte ca NumericUpDown s-o confirme
                int typed;
                UpdateSlaveNote(int.TryParse(nSlave.Text.Trim(), out typed) ? typed : (int)nSlave.Value);
            };
            Load += (s, e) => UpdateSlaveNote((int)nSlave.Value);
        }

        void UpdateSlaveNote(int id)
        {
            string note = SlaveNote != null ? SlaveNote(id) : null;
            lSlaveNote.Text = note ?? "";
            lSlaveNote.ForeColor = note != null && note.StartsWith("ⓘ") ? Ui.Muted : Ui.Warn;
        }

        // A3: ce intră în listă, înainte de OK – „Se adaugă 10 × FLOAT32 → 4x HR 3000…3019 · Modicon 43001…43020”
        string Describe(out bool ok)
        {
            ok = false;
            int addr;
            if (!Ui.ParseAddr(tAddr.Text, out addr)) return "Adresă invalidă: 0…65535 sau hex 0x…";
            var area = Ui.Get<Area>(cArea);
            bool bit = AreaInfo.IsBit(area);
            var type = bit ? DataType.Bool : Ui.Get<DataType>(cType);
            int step = bit ? 1 : Codec.Words(type);
            // NumericUpDown: în timp ce tastezi, Text e înaintea lui Value; după o schimbare din cod, Value e cel nou
            int n;
            if (!typedCount || !int.TryParse(nCount.Text.Trim(), out n) || n < 1) n = (int)nCount.Value;
            n = Math.Min(2000, n);
            int last = addr + (n - 1) * step + step - 1;
            if (last > 65535) return "Intervalul depășește adresa 65535 (ar ajunge la " + last + ").";
            double sc;
            double so; string sr;
            if (!bit && !Scaling.TryParse(tScale.Text, out sc, out so, out sr)) return Scaling.Help;
            ok = true;
            string what = bit ? Ui.Count(n, area == Area.Coil ? "coil" : "intrare discretă", area == Area.Coil ? "coil-uri" : "intrări discrete")
                              : n + " × " + Codec.Name(type) + (Codec.Is16(type) ? "" : " " + Codec.OrderLabel(type, Ui.Get<WordOrder>(cOrder)));
            string range = AreaInfo.Short(area) + " " + addr + (last > addr ? "…" + last : "");
            string modicon = Ui.Modicon(area, addr) + (last > addr ? "…" + Ui.Modicon(area, last) : "");
            string regs = bit ? "" : "  (" + Ui.Count(last - addr + 1, "registru", "registre") + ")";
            return "Se adaugă " + what + " pe ID " + nSlave.Value + "\n→  " + range + regs + "  ·  Modicon " + modicon;
        }

        bool typedCount;

        void UpdateSummary()
        {
            bool ok;
            var txt = Describe(out ok);
            lSum.Text = txt;
            lSum.ForeColor = ok ? Ui.Accent : Ui.Err;
            if (ok) lErr.Text = "";
        }

        void Build()
        {
            bool valid;
            var why = Describe(out valid);
            if (!valid) { lErr.Text = why; return; }
            int addr;
            Ui.ParseAddr(tAddr.Text, out addr);
            var area = Ui.Get<Area>(cArea);
            var type = AreaInfo.IsBit(area) ? DataType.Bool : Ui.Get<DataType>(cType);
            int step = AreaInfo.IsBit(area) ? 1 : Codec.Words(type);
            int n = (int)nCount.Value;
            double scale = 1, offset = 0; string range = "";
            if (!AreaInfo.IsBit(area)) Scaling.TryParse(tScale.Text, out scale, out offset, out range);
            string baseName = tName.Text.Trim();
            for (int i = 0; i < n; i++)
            {
                var tg = new Tag { Slave = (byte)nSlave.Value, Area = area, Address = addr + i * step, Type = type, Order = Ui.Get<WordOrder>(cOrder), Unit = tUnit.Text.Trim(), Scale = scale, Offset = offset, Range = range };
                tg.Name = baseName.Length == 0 ? tg.AutoName() : (n == 1 ? baseName : baseName + " " + (i + 1));
                Result.Add(tg);
            }
            DialogResult = DialogResult.OK;
        }
    }

    // ---------------- scriere ----------------
    class WriteDialog : AppForm
    {
        readonly Func<ModbusClient> getClient;
        public string ConnText = "";            // conexiunea, pentru jurnalul scrierilor
        public Action<string, bool> Done;       // rezultatul fiecărei scrieri, pentru istoricul din bara de stare
        public Action<byte, Area, int, bool> Verified;   // 1.17: rândul din tabel arată dacă aparatul a păstrat valoarea
        NumericUpDown nSlave;
        TextBox tAddr, tVal, tScale, tModicon, tPlc;
        ComboBox cArea, cType, cOrder, cModel;
        Label lAddrInfo;
        RadioButton rOn, rOff;
        CheckBox chkMulti;
        Label lRes, lRegs;
        Button bWrite;
        Panel valPanel, coilPanel;

        public WriteDialog(Func<ModbusClient> getClient, Tag tag, int defaultSlave = 1)
        {
            this.getClient = getClient;
            Text = "Scriere";
            Font = new Font("Segoe UI", 9.5f);
            AutoScaleMode = AutoScaleMode.Dpi;
            FormBorderStyle = FormBorderStyle.FixedDialog; MaximizeBox = false; MinimizeBox = false;
            StartPosition = FormStartPosition.CenterParent;

            var t = Ui.Form2Col();
            nSlave = new NumericUpDown { Minimum = 0, Maximum = 255, Value = Math.Max(0, Math.Min(255, defaultSlave)), Width = 80 };
            cArea = Ui.AreaCombo(true);
            tAddr = new TextBox { Width = 110, Text = "0" };
            cType = Ui.TypeCombo();
            cOrder = Ui.OrderCombo(); cOrder.Width = 230;
            tScale = new TextBox { Width = 150, Text = "1" };
            new ToolTip().SetToolTip(tScale, Scaling.Help);

            valPanel = new Panel { AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink };
            tVal = new TextBox { Width = 200, Font = new Font("Consolas", 12f) };
            valPanel.Controls.Add(tVal);
            coilPanel = new FlowLayoutPanel { AutoSize = true, WrapContents = false };
            rOn = new RadioButton { Text = "ON (1)", AutoSize = true, Checked = true };
            rOff = new RadioButton { Text = "OFF (0)", AutoSize = true };
            coilPanel.Controls.Add(rOn); coilPanel.Controls.Add(rOff);
            var valHost = new FlowLayoutPanel { AutoSize = true, WrapContents = false, Margin = new Padding(0) };
            valHost.Controls.Add(valPanel); valHost.Controls.Add(coilPanel);

            chkMulti = new CheckBox { Text = "Folosește FC16 / FC15 și pentru un singur element", AutoSize = true };

            tModicon = new TextBox { Width = 110 };
            var plcRow = AddrSync.PlcRow(out cModel, out tPlc);
            lAddrInfo = new Label { AutoSize = false, ForeColor = Ui.Muted, Size = new Size(440, 36), Margin = new Padding(0, 0, 0, 2) };   // mărime fixă: fereastra nu sare când apare textul
            Ui.Row(t, "Slave ID:", nSlave);
            Ui.Row(t, "Zonă:", cArea);
            Ui.Row(t, "Adresă (0-based):", tAddr);
            Ui.Row(t, "sau Modicon:", tModicon);
            Ui.Row(t, "sau adresă PLC:", plcRow);
            t.Controls.Add(new Label { AutoSize = true }); t.Controls.Add(lAddrInfo);
            Ui.Row(t, "Tip de date:", cType);
            Ui.Row(t, "Ordine octeți:", cOrder);
            Ui.Row(t, "Scală:", tScale);
            Ui.Row(t, "Valoare:", valHost);
            t.Controls.Add(chkMulti); t.SetColumnSpan(chkMulti, 2);
            lRegs = new Label { AutoSize = true, ForeColor = Ui.Muted, Font = new Font("Consolas", 9.5f), Margin = new Padding(0, 6, 0, 0) };
            t.Controls.Add(lRegs); t.SetColumnSpan(lRegs, 2);
            lRes = new Label { AutoSize = true, MaximumSize = new Size(420, 0), Margin = new Padding(0, 6, 0, 0) };
            t.Controls.Add(lRes); t.SetColumnSpan(lRes, 2);

            var btns = new FlowLayoutPanel { FlowDirection = FlowDirection.RightToLeft, AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink, WrapContents = false, Anchor = AnchorStyles.Right, Margin = new Padding(0, 8, 0, 0) };
            bWrite = new Button { Text = "Scrie", AutoSize = true };
            var close = new Button { Text = "Închide", AutoSize = true, DialogResult = DialogResult.Cancel };
            btns.Controls.Add(close); btns.Controls.Add(bWrite);
            t.Controls.Add(btns); t.SetColumnSpan(btns, 2);
            Controls.Add(t);
            var refit = Ui.Fit(this, t);
            refitAll = refit;
            AcceptButton = bWrite; CancelButton = close;

            if (tag != null)
            {
                nSlave.Value = tag.Slave;
                if (AreaInfo.Writable(tag.Area)) Ui.Select(cArea, tag.Area);
                tAddr.Text = tag.Address.ToString(CultureInfo.InvariantCulture);
                if (!AreaInfo.IsBit(tag.Area)) Ui.Select(cType, tag.Type);
                Ui.Select(cOrder, tag.Order);
                tScale.Text = Scaling.Show(tag);
                if (tag.HasValue && !AreaInfo.IsBit(tag.Area) && tag.Type != DataType.Bin16) tVal.Text = tag.ValueText;
                if (tag.HasValue && AreaInfo.IsBit(tag.Area)) { rOn.Checked = tag.Value == 0; rOff.Checked = tag.Value != 0; }
            }

            EventHandler sync = (s, e) =>
            {
                bool bit = AreaInfo.IsBit(Ui.Get<Area>(cArea));
                cType.Enabled = cOrder.Enabled = tScale.Enabled = !bit;
                valPanel.Visible = !bit; coilPanel.Visible = bit;
                Preview();
                if (IsHandleCreated) refit();
            };
            cArea.SelectedIndexChanged += sync;
            var addrSync = new AddrSync(cArea, tAddr, tModicon, cModel, tPlc, lAddrInfo);
            addrSync.PlcUsed = m => { if (!Codec.Is16(Ui.Get<DataType>(cType))) Ui.Select(cOrder, Codec.Normalize(Ui.Get<DataType>(cType), m.DefaultOrder)); };
            Ui.FillOrders(cOrder, Ui.Get<DataType>(cType));
            cType.SelectedIndexChanged += (s, e) => { Ui.FillOrders(cOrder, Ui.Get<DataType>(cType)); Preview(); };
            cOrder.SelectedIndexChanged += (s, e) => Preview();
            tVal.TextChanged += (s, e) => Preview();
            tScale.TextChanged += (s, e) => Preview();
            sync(null, null);
            bWrite.Click += (s, e) => DoWrite();
            Shown += (s, e) => { if (tVal.Visible) { tVal.Focus(); tVal.SelectAll(); } };
        }

        // B7: factor sau domeniu (0…27648 → 0…10)
        bool ScaleSpec(out double factor, out double offset, out bool range)
        {
            string r;
            bool ok = Scaling.TryParse(tScale.Text, out factor, out offset, out r);
            if (!ok) { factor = 1; offset = 0; }
            range = r.Length > 0;
            return ok;
        }

        double Scale()
        {
            double d;
            return Codec.TryParseNumber(tScale.Text, out d) && d != 0 ? d : 1;
        }

        ushort[] Words(out string err)
        {
            double f, o; bool range;
            if (!ScaleSpec(out f, out o, out range)) { err = Scaling.Help; return null; }
            return Scaling.Encode(Ui.Get<DataType>(cType), Ui.Get<WordOrder>(cOrder), f, o, range, tVal.Text, out err);
        }

        void Preview()
        {
            if (AreaInfo.IsBit(Ui.Get<Area>(cArea))) { lRegs.Text = ""; return; }
            if (tVal.Text.Trim().Length == 0) { lRegs.Text = ""; return; }
            string err;
            var w = Words(out err);
            if (w == null) { lRegs.Text = err; lRegs.ForeColor = Ui.Err; return; }
            lRegs.ForeColor = Ui.Muted;
            var parts = new string[w.Length];
            for (int i = 0; i < w.Length; i++) parts[i] = "0x" + w[i].ToString("X4") + " (" + w[i] + ")";
            lRegs.Text = "Se trimite: " + string.Join("  ", parts);
        }

        void DoWrite()
        {
            var client = getClient();
            if (client == null) { Show("Nu ești conectat.", false); return; }
            int addr;
            if (!Ui.ParseAddr(tAddr.Text, out addr)) { Show("Adresă: un număr 0…65535 (sau hex 0x…); pentru 40001 folosește câmpul Modicon.", false); return; }
            byte slave = (byte)nSlave.Value;
            var area = Ui.Get<Area>(cArea);
            bool multi = chkMulti.Checked;
            bool on = rOn.Checked;
            ushort[] words = null;
            DataType type = DataType.Int16; WordOrder order = WordOrder.ABCD; double scale = 1, offset = 0;
            if (!AreaInfo.IsBit(area))
            {
                string err;
                words = Words(out err);
                if (words == null) { Show(err, false); return; }
                type = Ui.Get<DataType>(cType); order = Ui.Get<WordOrder>(cOrder);
                bool rg; ScaleSpec(out scale, out offset, out rg);
            }
            bWrite.Enabled = false;
            lRes.ForeColor = Ui.Muted; lRes.Text = "Se scrie…";
            string shownValue = words == null ? (on ? "ON" : "OFF") : tVal.Text.Trim();
            string conn = ConnText;
            UsedSlave = slave;
            ThreadPool.QueueUserWorkItem(_ =>
            {
                string msg, errText = null, logResult; bool ok; Color col;
                try
                {
                    if (words == null) { if (multi) client.WriteCoils(slave, addr, new[] { on }); else client.WriteCoil(slave, addr, on); }
                    else if (words.Length == 1 && !multi) client.WriteReg(slave, addr, words[0]);
                    else client.WriteRegs(slave, addr, words);
                    ok = true;
                }
                catch (Exception ex) { ok = false; errText = ex.Message; }
                string fc = WriteLog.Function(area, multi, words, on).Split(' ')[0];
                bool kept = false, judged = !ok;
                if (!ok)
                {
                    msg = "Eroare: " + errText; col = Ui.Err; logResult = "EROARE: " + errText;
                }
                else if (slave == 0)
                {
                    msg = "Scris „" + shownValue + "” (" + fc + ", broadcast – aparatele nu răspund, deci nu citesc înapoi)"; col = Ui.Ok; logResult = "OK (broadcast)";
                }
                else
                {
                    // A8: citim înapoi, ca să știi că aparatul a păstrat valoarea, nu doar că a răspuns
                    string back = null, backErr = null; bool same = false;
                    try
                    {
                        if (words == null) { bool b = client.ReadBits(slave, Area.Coil, addr, 1)[0]; back = b ? "ON" : "OFF"; same = b == on; }
                        else
                        {
                            var r = client.ReadRegs(slave, Area.HoldingRegister, addr, words.Length);
                            double bv = Codec.Decode(r, 0, type, order, scale, out back);
                            if (offset != 0) back = Codec.Fmt(bv + offset);
                            same = true;
                            for (int i = 0; i < words.Length; i++) if (r[i] != words[i]) same = false;
                        }
                    }
                    catch (Exception ex) { backErr = ex.Message; }
                    kept = same; judged = backErr == null;
                    if (backErr != null) { msg = "Scris „" + shownValue + "” (" + fc + "), dar citirea înapoi a eșuat: " + backErr; col = Ui.Warn; logResult = "OK, citirea înapoi a eșuat: " + backErr; }
                    else if (same) { msg = "Scris „" + shownValue + "” → citit „" + back + "”  ✓  (" + fc + ")"; col = Ui.Ok; logResult = "OK, citit înapoi " + back; }
                    else { msg = "Scris „" + shownValue + "” → citit „" + back + "” – aparatul a păstrat altă valoare (limită, rotunjire sau registru doar de citire?)"; col = Ui.Warn; logResult = "OK, dar citit înapoi " + back + " (diferit)"; }
                }
                WriteLog.Add(conn, slave, area, addr, "", shownValue, multi, words, on, logResult);
                try { BeginInvoke(new Action(() => { Show(msg, col); bWrite.Enabled = true; })); } catch { }
                var ver = Verified; if (ver != null && judged) ver(slave, area, addr, kept);
                var done = Done;
                if (done != null)
                    done(msg.Replace("Eroare: ", "Nu s-a scris „" + shownValue + "”: ") + "  –  " + AreaInfo.Short(area) + " " + addr + " @" + slave + " (fereastra Scriere)", ok);
            });
        }

        public bool Multi { set { chkMulti.Checked = value; } }
        public int UsedSlave = -1;   // ultimul ID în care s-a scris (fereastra principală îl ține minte); -1 = niciunul

        void Show(string msg, bool ok) { Show(ok ? "✓ " + msg : msg, ok ? Ui.Ok : Ui.Err); }

        void Show(string msg, Color col)
        {
            lRes.Text = msg + "  (" + DateTime.Now.ToString("HH:mm:ss") + ")";
            lRes.ForeColor = col;
            if (refitAll != null) refitAll();
        }
        Action refitAll;
    }
}

namespace ModbusScanner
{
    using System;
    using System.Diagnostics;
    using System.Drawing;
    using System.IO;
    using System.Windows.Forms;

    // Fereastra "Despre": versiune, autor, manual, folderul cu setări.
    class AboutForm : AppForm
    {
        public const string AppName = "BlueModbus Scanner";
        public const string Author = "Gabriel Baraboi";
        public const string ManualFile = "Manual_BlueModbus_Scanner.pdf";

        public static string VersionText
        {
            get { var v = typeof(AboutForm).Assembly.GetName().Version; return v.Major + "." + v.Minor + "." + v.Build; }
        }

        public static string ManualPath
        {
            get { return Path.Combine(AppDomain.CurrentDomain.BaseDirectory, ManualFile); }
        }

        public AboutForm()
        {
            Text = "Despre " + AppName;
            FormBorderStyle = FormBorderStyle.FixedDialog;
            MaximizeBox = false; MinimizeBox = false; ShowInTaskbar = false;
            StartPosition = FormStartPosition.CenterParent;
            Font = new Font("Segoe UI", 9.5f);
            AutoScaleMode = AutoScaleMode.Dpi;

            var t = new TableLayoutPanel { ColumnCount = 2, RowCount = 1, AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink, Padding = new Padding(16, 16, 16, 12) };
            t.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
            t.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));

            var pic = new PictureBox { Size = new Size(48, 48), SizeMode = PictureBoxSizeMode.Zoom, Margin = new Padding(0, 2, 14, 0) };
            try { var ic = Icon.ExtractAssociatedIcon(Application.ExecutablePath); if (ic != null) pic.Image = new Icon(ic, 48, 48).ToBitmap(); } catch { }
            t.Controls.Add(pic, 0, 0);

            var col = new FlowLayoutPanel { FlowDirection = FlowDirection.TopDown, WrapContents = false, AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink, Margin = new Padding(0) };
            col.Controls.Add(new Label { Text = AppName, AutoSize = true, Font = new Font("Segoe UI", 14f, FontStyle.Bold), Margin = new Padding(0, 0, 0, 2) });
            col.Controls.Add(new Label { Text = "Versiunea " + VersionText, AutoSize = true, Margin = new Padding(1, 0, 0, 10) });
            col.Controls.Add(new Label { Text = "Autor: " + Author, AutoSize = true, Font = new Font(Font, FontStyle.Bold), Margin = new Padding(1, 0, 0, 10) });
            col.Controls.Add(new Label
            {
                Text = "Citire, scriere, căutare și decodare Modbus RTU (COM),\nModbus TCP și RTU over TCP. Terminal, parser, convertor HEX,\nsimulator de slave.",
                AutoSize = true, ForeColor = Ui.Muted, Margin = new Padding(1, 0, 0, 8)
            });
            col.Controls.Add(new Label
            {
                Text = "⚠ Unealtă de test și diagnoză pentru uz intern, nu produs profesional.\n" +
                       "Nu e certificată și nu are garanții. Nu o folosi pentru comanda sau\n" +
                       "monitorizarea permanentă a unei instalații. Verifică adresa și valoarea\n" +
                       "înainte de orice scriere: registrele se modifică direct în echipament.",
                AutoSize = true, ForeColor = Color.FromArgb(150, 90, 0), Margin = new Padding(1, 0, 0, 10)
            });
            col.Controls.Add(new Label
            {
                Text = "Setări: " + Program.DataDir + "\n.NET " + Environment.Version + "  ·  " + Environment.OSVersion.VersionString,
                AutoSize = true, ForeColor = Ui.Muted, Font = new Font("Segoe UI", 8.5f), Margin = new Padding(1, 0, 0, 12)
            });

            var btns = new FlowLayoutPanel { AutoSize = true, WrapContents = false, Margin = new Padding(0) };
            var bManual = new Button { Text = "Manual (PDF)", AutoSize = true, Enabled = File.Exists(ManualPath) };
            bManual.Click += (s, e) => Open(ManualPath);
            if (!bManual.Enabled) new ToolTip().SetToolTip(bManual, "Manualul se instalează odată cu programul (" + ManualFile + " lângă exe).");
            var bFolder = new Button { Text = "Folderul cu setări", AutoSize = true };
            bFolder.Click += (s, e) => Open(Program.DataDir);
            var bOk = new Button { Text = "OK", AutoSize = true, DialogResult = DialogResult.OK, Margin = new Padding(16, 3, 0, 3) };
            btns.Controls.Add(bManual); btns.Controls.Add(bFolder); btns.Controls.Add(bOk);
            // 1.10: scalarea Windows (125 %, 150 %): mărimile fixe cresc odată cu textul; se poate opri dacă arată ciudat
            var chkDpi = new CheckBox
            {
                Text = "Mărește listele și câmpurile odată cu scalarea Windows (" + (int)Math.Round(Theme.Dpi * 100) + " % acum; se aplică la repornire)",
                AutoSize = true, Checked = !Theme.DpiAwareOff, Margin = new Padding(0, 4, 0, 8)
            };
            chkDpi.CheckedChanged += (s, e) => { Theme.DpiAwareOff = !chkDpi.Checked; var mf = Owner as MainForm; if (mf != null) mf.SaveSettingsNow(); };
            col.Controls.Add(chkDpi);
            // 1.19: versiuni noi
            var chkUpd = new CheckBox { Text = "Caută singur versiuni noi pe GitHub, o dată pe zi (nu instalează nimic fără tine)", AutoSize = true, Checked = Updater.Auto, Margin = new Padding(0, 0, 0, 4) };
            chkUpd.CheckedChanged += (s, e) => { Updater.Auto = chkUpd.Checked; var mf = Owner as MainForm; if (mf != null) mf.SaveSettingsNow(); };
            col.Controls.Add(chkUpd);
            var upd = new FlowLayoutPanel { AutoSize = true, WrapContents = false, Margin = new Padding(0, 0, 0, 10) };
            var bUpd = new Button { Text = "Actualizări…", AutoSize = true };
            var lUpd = new Label { AutoSize = false, Size = new Size(400, 38), TextAlign = ContentAlignment.MiddleLeft, ForeColor = Ui.Muted, Margin = new Padding(6, 0, 0, 0) };
            bUpd.Click += (s, e) =>
            {
                var mf = Owner as MainForm; if (mf == null) return;
                mf.CheckUpdate((text, ok, u) =>
                {
                    if (IsDisposed) return;
                    lUpd.Text = text; lUpd.ForeColor = ok ? Ui.Muted : Ui.Warn;
                    if (u != null) mf.ShowUpdate(this);
                });
            };
            upd.Controls.Add(bUpd); upd.Controls.Add(lUpd);
            col.Controls.Add(upd);
            col.Controls.Add(btns);
            t.Controls.Add(col, 1, 0);

            Controls.Add(t);
            AcceptButton = bOk; CancelButton = bOk;
            Ui.Fit(this, t);
        }

        void Open(string path)
        {
            try { Process.Start(path); }
            catch (Exception ex) { MessageBox.Show(this, ex.Message, "Nu se poate deschide", MessageBoxButtons.OK, MessageBoxIcon.Warning); }
        }
    }
}
