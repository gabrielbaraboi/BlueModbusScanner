using System;
using System.Collections.Generic;
using System.Drawing;
using System.Globalization;
using System.Threading;
using System.Windows.Forms;

namespace ModbusScanner
{
    // Button bar that wraps to the next line when it does not fit (FlowLayoutPanel with WrapContents).
    // On Windows, TableLayoutPanel sometimes measures it with a width close to 0: each control would take its own line,
    // and the AutoSize row stays much too tall (large empty space above / below, different from tab to tab).
    // Here the height is always computed for the real width the bar will have.
    class WrapFlow : FlowLayoutPanel
    {
        int lastW = -1;
        bool relayoutQueued;

        public WrapFlow() { AutoSize = true; AutoSizeMode = AutoSizeMode.GrowAndShrink; WrapContents = true; }

        // width of the cell that holds the bar (without its margins)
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

        // the width changed (window enlarged / shrunk): if the bar now has another number of lines,
        // the parents redo their layout, so their row has exactly the height of the bar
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
        // text colours: meant for a white background, lighter on the dark theme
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

        // rebuilds the order list by type (16 bits: AB / BA), keeping the choice if possible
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

        // classic notation: 4x HR address 0 = 40001; above 9999 → 6 digits (410000)
        public static string Modicon(Area a, int addr)
        {
            int pre = a == Area.Coil ? 0 : a == Area.DiscreteInput ? 1 : a == Area.InputRegister ? 3 : 4;
            int n = addr + 1;
            return pre.ToString(CultureInfo.InvariantCulture) + (n <= 9999 ? n.ToString("D4", CultureInfo.InvariantCulture) : n.ToString("D5", CultureInfo.InvariantCulture));
        }

        // “40001”, “400001”, “4x0001”, “4:1” → area + 0-based address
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

        // Form.AutoSize with docked panels behaves differently on Windows: the window size is computed here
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

        // “1 register”, “12 registers”; Romanian adds “de” from 20 up (40 de registre, but 101 registre)
        public static string Count(int n, string one, string many)
        {
            if (n == 1) return "1 " + one;
            int r = n % 100;
            return n + (n >= 20 && (r == 0 || r >= 20) ? Lang.T(" ") : " ") + many;
        }

        // Question with buttons that name the action (“Replace / Add / Cancel”), not Yes / No.
        // Returns the index of the pressed button. The last button is “Cancel”: also answers Esc and closing the window.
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

        // C4: the small “enter a value” window, the same everywhere. validate returns the error text or null;
        // on error the window stays open and tells which value is right. null = Cancel.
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
                var no = new Button { Text = Lang.T("Cancel"), AutoSize = true, MinimumSize = new Size(80, 0), DialogResult = DialogResult.Cancel };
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

        // IDs not used for reading: 0 = broadcast on RTU, 248…255 reserved.
        // On direct Modbus TCP, 0 and 255 mean “the device at this IP” and are normal.
        // Returns null if the ID is an ordinary one; the text starts with ⚠ (warning) or ⓘ (information only).
        public static string SlaveIdNote(int id, Conn conn)
        {
            bool tcp = conn == Conn.Tcp;
            if (id == 0)
                return tcp ? Lang.T("ⓘ ID 0: a device directly on TCP usually accepts it; through a gateway to RS485 it is broadcast (no response).")
                           : Lang.T("⚠ ID 0 = broadcast: devices execute writes but do not answer reads.");
            if (id >= 248)
            {
                if (tcp && id == 255) return null;
                return tcp ? Lang.T("⚠ IDs 248…254 are reserved: a gateway to RS485 does not forward them.")
                           : Lang.T("⚠ IDs 248…255 are reserved in Modbus RTU: devices do not answer them.");
            }
            return null;
        }
    }

    // The address can be written in three ways, kept in sync: 0-based, Modicon (40001) or PLC address (HD0).
    class AddrSync
    {
        readonly ComboBox cArea, cModel;
        readonly TextBox tAddr, tModicon, tPlc;
        readonly Label lInfo;
        bool syncing;
        public Action<PlcModel> PlcUsed;   // e.g. sets the PLC's default order (Xinje = CDAB)

        public AddrSync(ComboBox area, TextBox addr, TextBox modicon, ComboBox model, TextBox plc, Label info)
        {
            cArea = area; tAddr = addr; tModicon = modicon; cModel = model; tPlc = plc; lInfo = info;
            cModel.Items.Add(new Item<int>(-1, Lang.T("— no PLC —")));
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

        // the chosen model is the same across the application (and in the “PLC address” column)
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
            else if (tAddr.Text.Trim().Length > 0) Info(Lang.T("Invalid address (0…65535, or hex 0x…)."), true);
            syncing = false;
        }

        void FromModicon()
        {
            var txt = tModicon.Text.Trim();
            if (txt.Length == 0) return;
            Area a; int addr;
            if (!Ui.TryParseModicon(txt, out a, out addr)) { Info(Lang.T("Modicon: 5 or 6 digits, the first one is the area – 40001 = HR 0, 30001 = IR 0, 00001 = coil 0, 10001 = DI 0."), true); return; }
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
            if (!ok) { Info(AreaInfo.Name(a) + Lang.T(" cannot be used here (read only)."), true); return false; }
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

    // ---------------- adding registers ----------------
    class AddDialog : AppForm
    {
        NumericUpDown nSlave, nCount;
        TextBox tAddr, tName, tModicon, tPlc, tUnit, tScale;
        ComboBox cArea, cType, cOrder, cModel;
        Label lErr, lAddrInfo, lSlaveNote, lSum;
        public List<Tag> Result = new List<Tag>();
        // warning next to Slave ID (ID 0, 248…255); null = none (e.g. in the simulator, where any ID is allowed)
        public Func<int, string> SlaveNote;

        // address / count / scale: suggested by the main window (from the selected row, the last count used)
        public AddDialog(int slave, Area area, DataType type, WordOrder order, int address = 0, int count = 10, double scale = 1)
        {
            Text = Lang.T("Add registers");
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
            lAddrInfo = new Label { AutoSize = false, ForeColor = Ui.Muted, Size = new Size(440, 36), Margin = new Padding(0, 0, 0, 2) };   // fixed size: the window does not jump when the text appears
            var slaveRow = new FlowLayoutPanel { AutoSize = true, WrapContents = false, Margin = new Padding(0) };
            lSlaveNote = new Label { AutoSize = false, Size = new Size(350, 34), ForeColor = Ui.Warn, Margin = new Padding(8, 0, 0, 0), TextAlign = ContentAlignment.MiddleLeft };
            slaveRow.Controls.Add(nSlave); slaveRow.Controls.Add(lSlaveNote);
            Ui.Row(t, "Slave ID:", slaveRow);
            Ui.Row(t, Lang.T("Area:"), cArea);
            Ui.Row(t, Lang.T("Start address (0-based):"), tAddr);
            Ui.Row(t, Lang.T("or Modicon (40001…):"), tModicon);
            Ui.Row(t, Lang.T("or PLC address:"), plcRow);
            t.Controls.Add(new Label { AutoSize = true }); t.Controls.Add(lAddrInfo);
            Ui.Row(t, Lang.T("Number of items:"), nCount);
            Ui.Row(t, Lang.T("Data type:"), cType);
            Ui.Row(t, Lang.T("Byte order:"), cOrder);
            var scaleRow = new FlowLayoutPanel { AutoSize = true, WrapContents = false, Margin = new Padding(0) };
            scaleRow.Controls.Add(tScale);
            tScale.Width = 150;
            scaleRow.Controls.Add(new Label { Text = Lang.T("0.1, /10 or range: 0…27648 → 0…10"), AutoSize = true, ForeColor = Ui.Muted, Margin = new Padding(8, 4, 0, 0) });
            Ui.Row(t, Lang.T("Scale:"), scaleRow);
            Ui.Row(t, Lang.T("Unit / states (optional):"), tUnit);
            Ui.Row(t, Lang.T("Name (optional):"), tName);
            var hint = new Label { AutoSize = true, ForeColor = Ui.Muted, MaximumSize = new Size(420, 0), Margin = new Padding(0, 6, 0, 0),
                Text = Lang.T("Write the address any way you like: 0-based (decimal or 0x…), Modicon from the manual (40001 = HR 0) or the PLC address itself (HD0, D100, X10). The fields fill each other in. For 32/64 bits the addresses go up by 2 / by 4. In the unit you can also write states: “0=Off, 1=On, 2=Fault” – they appear next to the value.") };
            t.Controls.Add(hint); t.SetColumnSpan(hint, 2);
            lSum = new Label { AutoSize = false, Size = new Size(600, 40), ForeColor = Ui.Accent, Margin = new Padding(0, 8, 0, 0), Font = new Font(Font, FontStyle.Bold) };
            t.Controls.Add(lSum); t.SetColumnSpan(lSum, 2);
            lErr = new Label { AutoSize = true, ForeColor = Ui.Err };
            t.Controls.Add(lErr); t.SetColumnSpan(lErr, 2);

            var btns = new FlowLayoutPanel { FlowDirection = FlowDirection.RightToLeft, AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink, WrapContents = false, Anchor = AnchorStyles.Right, Margin = new Padding(0, 8, 0, 0) };
            var ok = new Button { Text = Lang.T("Add"), AutoSize = true, DialogResult = DialogResult.None };
            var cancel = new Button { Text = Lang.T("Cancel"), AutoSize = true, DialogResult = DialogResult.Cancel };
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
                // the typed value, before NumericUpDown confirms it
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

        // A3: what goes in the list, before OK – “Adding 10 × FLOAT32 → 4x HR 3000…3019 · Modicon 43001…43020”
        string Describe(out bool ok)
        {
            ok = false;
            int addr;
            if (!Ui.ParseAddr(tAddr.Text, out addr)) return Lang.T("Invalid address: 0…65535 or hex 0x…");
            var area = Ui.Get<Area>(cArea);
            bool bit = AreaInfo.IsBit(area);
            var type = bit ? DataType.Bool : Ui.Get<DataType>(cType);
            int step = bit ? 1 : Codec.Words(type);
            // NumericUpDown: while typing, Text is ahead of Value; after a change from code, Value is the new one
            int n;
            if (!typedCount || !int.TryParse(nCount.Text.Trim(), out n) || n < 1) n = (int)nCount.Value;
            n = Math.Min(2000, n);
            int last = addr + (n - 1) * step + step - 1;
            if (last > 65535) return Lang.T("The range goes past address 65535 (it would reach ") + last + ").";
            double sc;
            double so; string sr;
            if (!bit && !Scaling.TryParse(tScale.Text, out sc, out so, out sr)) return Scaling.Help;
            ok = true;
            string what = bit ? Ui.Count(n, area == Area.Coil ? "coil" : Lang.T("discrete input"), area == Area.Coil ? Lang.T("coils") : Lang.T("discrete inputs"))
                              : n + " × " + Codec.Name(type) + (Codec.Is16(type) ? "" : " " + Codec.OrderLabel(type, Ui.Get<WordOrder>(cOrder)));
            string range = AreaInfo.Short(area) + " " + addr + (last > addr ? "…" + last : "");
            string modicon = Ui.Modicon(area, addr) + (last > addr ? "…" + Ui.Modicon(area, last) : "");
            string regs = bit ? "" : "  (" + Ui.Count(last - addr + 1, Lang.T("register"), Lang.T("registers")) + ")";
            return Lang.T("Adding ") + what + Lang.T(" on ID ") + nSlave.Value + "\n→  " + range + regs + "  ·  Modicon " + modicon;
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

    // ---------------- writing ----------------
    class WriteDialog : AppForm
    {
        readonly Func<ModbusClient> getClient;
        public string ConnText = "";            // the connection, for the write log
        public Action<string, bool> Done;       // the result of each write, for the status bar history
        public Action<byte, Area, int, bool> Verified;   // 1.17: the table row shows whether the device kept the value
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
            Text = Lang.T("Write");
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

            chkMulti = new CheckBox { Text = Lang.T("Use FC16 / FC15 for a single item too"), AutoSize = true };

            tModicon = new TextBox { Width = 110 };
            var plcRow = AddrSync.PlcRow(out cModel, out tPlc);
            lAddrInfo = new Label { AutoSize = false, ForeColor = Ui.Muted, Size = new Size(440, 36), Margin = new Padding(0, 0, 0, 2) };   // fixed size: the window does not jump when the text appears
            Ui.Row(t, "Slave ID:", nSlave);
            Ui.Row(t, Lang.T("Area:"), cArea);
            Ui.Row(t, Lang.T("Address (0-based):"), tAddr);
            Ui.Row(t, Lang.T("or Modicon:"), tModicon);
            Ui.Row(t, Lang.T("or PLC address:"), plcRow);
            t.Controls.Add(new Label { AutoSize = true }); t.Controls.Add(lAddrInfo);
            Ui.Row(t, Lang.T("Data type:"), cType);
            Ui.Row(t, Lang.T("Byte order:"), cOrder);
            Ui.Row(t, Lang.T("Scale:"), tScale);
            Ui.Row(t, Lang.T("Value:"), valHost);
            t.Controls.Add(chkMulti); t.SetColumnSpan(chkMulti, 2);
            lRegs = new Label { AutoSize = true, ForeColor = Ui.Muted, Font = new Font("Consolas", 9.5f), Margin = new Padding(0, 6, 0, 0) };
            t.Controls.Add(lRegs); t.SetColumnSpan(lRegs, 2);
            lRes = new Label { AutoSize = true, MaximumSize = new Size(420, 0), Margin = new Padding(0, 6, 0, 0) };
            t.Controls.Add(lRes); t.SetColumnSpan(lRes, 2);

            var btns = new FlowLayoutPanel { FlowDirection = FlowDirection.RightToLeft, AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink, WrapContents = false, Anchor = AnchorStyles.Right, Margin = new Padding(0, 8, 0, 0) };
            bWrite = new Button { Text = Lang.T("Write##2"), AutoSize = true };
            var close = new Button { Text = Lang.T("Close"), AutoSize = true, DialogResult = DialogResult.Cancel };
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

        // B7: factor or range (0…27648 → 0…10)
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
            lRegs.Text = Lang.T("Will send: ") + string.Join("  ", parts);
        }

        void DoWrite()
        {
            var client = getClient();
            if (client == null) { Show(Lang.T("You are not connected."), false); return; }
            int addr;
            if (!Ui.ParseAddr(tAddr.Text, out addr)) { Show(Lang.T("Address: a number 0…65535 (or hex 0x…); for 40001 use the Modicon field."), false); return; }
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
            lRes.ForeColor = Ui.Muted; lRes.Text = Lang.T("Writing…");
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
                    msg = Lang.T("Error: ") + errText; col = Ui.Err; logResult = Lang.T("ERROR: ") + errText;
                }
                else if (slave == 0)
                {
                    msg = Lang.T("Wrote “") + shownValue + "” (" + fc + Lang.T(", broadcast – devices do not answer, so there is no read-back)"); col = Ui.Ok; logResult = "OK (broadcast)";
                }
                else
                {
                    // A8: read back, to know that the device kept the value, not only that it responded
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
                    if (backErr != null) { msg = Lang.T("Wrote “") + shownValue + "” (" + fc + Lang.T("), but the read-back failed: ") + backErr; col = Ui.Warn; logResult = Lang.T("OK, the read-back failed: ") + backErr; }
                    else if (same) { msg = Lang.T("Wrote “") + shownValue + Lang.T("” → read “") + back + "”  ✓  (" + fc + ")"; col = Ui.Ok; logResult = Lang.T("OK, read back ") + back; }
                    else { msg = Lang.T("Wrote “") + shownValue + Lang.T("” → read “") + back + Lang.T("” – the device kept another value (limit, rounding or read-only register?)"); col = Ui.Warn; logResult = Lang.T("OK, but read back ") + back + Lang.T(" (different)"); }
                }
                WriteLog.Add(conn, slave, area, addr, "", shownValue, multi, words, on, logResult);
                try { BeginInvoke(new Action(() => { Show(msg, col); bWrite.Enabled = true; })); } catch { }
                var ver = Verified; if (ver != null && judged) ver(slave, area, addr, kept);
                var done = Done;
                if (done != null)
                    done(msg.Replace(Lang.T("Error: "), Lang.T("Not written “") + shownValue + "”: ") + "  –  " + AreaInfo.Short(area) + " " + addr + " @" + slave + Lang.T(" (Write window)"), ok);
            });
        }

        public bool Multi { set { chkMulti.Checked = value; } }
        public int UsedSlave = -1;   // the last ID written to (the main window remembers it); -1 = none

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

    // The "About" window: version, author, manual, settings folder.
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
            Text = Lang.T("About ") + AppName;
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
            col.Controls.Add(new Label { Text = Lang.T("Version ") + VersionText, AutoSize = true, Margin = new Padding(1, 0, 0, 10) });
            col.Controls.Add(new Label { Text = Lang.T("Author: ") + Author, AutoSize = true, Font = new Font(Font, FontStyle.Bold), Margin = new Padding(1, 0, 0, 10) });
            col.Controls.Add(new Label
            {
                Text = Lang.T("Read, write, scan and decode Modbus RTU (COM),\nModbus TCP and RTU over TCP. Terminal, parser, HEX converter,\nslave simulator."),
                AutoSize = true, ForeColor = Ui.Muted, Margin = new Padding(1, 0, 0, 8)
            });
            col.Controls.Add(new Label
            {
                Text = Lang.T("⚠ Test and diagnostics tool for internal use, not a professional product.\n") +
                       Lang.T("It is not certified and has no warranty. Do not use it to control or\n") +
                       Lang.T("permanently monitor an installation. Check the address and the value\n") +
                       Lang.T("before every write: registers are changed directly in the device."),
                AutoSize = true, ForeColor = Color.FromArgb(150, 90, 0), Margin = new Padding(1, 0, 0, 10)
            });
            col.Controls.Add(new Label
            {
                Text = Lang.T("Settings: ") + Program.DataDir + "\n.NET " + Environment.Version + "  ·  " + Environment.OSVersion.VersionString,
                AutoSize = true, ForeColor = Ui.Muted, Font = new Font("Segoe UI", 8.5f), Margin = new Padding(1, 0, 0, 12)
            });

            var btns = new FlowLayoutPanel { AutoSize = true, WrapContents = false, Margin = new Padding(0) };
            var bManual = new Button { Text = "Manual (PDF)", AutoSize = true, Enabled = File.Exists(ManualPath) };
            bManual.Click += (s, e) => Open(ManualPath);
            if (!bManual.Enabled) new ToolTip().SetToolTip(bManual, Lang.T("The manual is installed together with the application (") + ManualFile + Lang.T(" next to the exe)."));
            var bFolder = new Button { Text = Lang.T("Settings folder"), AutoSize = true };
            bFolder.Click += (s, e) => Open(Program.DataDir);
            var bOk = new Button { Text = "OK", AutoSize = true, DialogResult = DialogResult.OK, Margin = new Padding(16, 3, 0, 3) };
            btns.Controls.Add(bManual); btns.Controls.Add(bFolder); btns.Controls.Add(bOk);
            // 1.10: Windows scaling (125 %, 150 %): fixed sizes grow with the text; can be turned off if it looks odd
            var chkDpi = new CheckBox
            {
                Text = Lang.T("Scale lists and fields with Windows display scaling (") + (int)Math.Round(Theme.Dpi * 100) + Lang.T(" % now; applied after a restart)"),
                AutoSize = true, Checked = !Theme.DpiAwareOff, Margin = new Padding(0, 4, 0, 8)
            };
            chkDpi.CheckedChanged += (s, e) => { Theme.DpiAwareOff = !chkDpi.Checked; var mf = Owner as MainForm; if (mf != null) mf.SaveSettingsNow(); };
            col.Controls.Add(chkDpi);
            // 1.20: language
            var pLang = new FlowLayoutPanel { AutoSize = true, WrapContents = false, Margin = new Padding(0, 0, 0, 8) };
            var cbLang = new ComboBox { DropDownStyle = ComboBoxStyle.DropDownList, Width = 110 };
            cbLang.Items.AddRange(new object[] { "English", "Română" }); cbLang.SelectedIndex = Lang.Chosen == "ro" ? 1 : 0;
            var lLang = new Label { Text = "", AutoSize = true, ForeColor = Ui.Muted, Margin = new Padding(8, 6, 0, 0) };
            var bLang = new Button { Text = Lang.T("Restart now"), AutoSize = true, Visible = false, Margin = new Padding(8, 0, 0, 0) };
            cbLang.SelectedIndexChanged += (s, e) =>
            {
                Lang.Chosen = cbLang.SelectedIndex == 1 ? "ro" : "en";
                var mf = Owner as MainForm; if (mf != null) mf.SaveSettingsNow();
                bLang.Visible = Lang.Chosen != Lang.Code;
                lLang.Text = bLang.Visible ? Lang.T("Applied after a restart.") : "";
            };
            bLang.Click += (s, e) => { var mf = Owner as MainForm; if (mf == null) return; DialogResult = DialogResult.OK; mf.RestartApp(); };
            pLang.Controls.Add(new Label { Text = "Language / Limba:", AutoSize = true, Margin = new Padding(0, 6, 4, 0) });
            pLang.Controls.Add(cbLang); pLang.Controls.Add(lLang); pLang.Controls.Add(bLang);
            col.Controls.Add(pLang);
            // 1.19: new versions
            var chkUpd = new CheckBox { Text = Lang.T("Look for new versions on GitHub once a day (nothing is installed without you)"), AutoSize = true, Checked = Updater.Auto, Margin = new Padding(0, 0, 0, 4) };
            chkUpd.CheckedChanged += (s, e) => { Updater.Auto = chkUpd.Checked; var mf = Owner as MainForm; if (mf != null) mf.SaveSettingsNow(); };
            col.Controls.Add(chkUpd);
            var upd = new FlowLayoutPanel { AutoSize = true, WrapContents = false, Margin = new Padding(0, 0, 0, 10) };
            var bUpd = new Button { Text = Lang.T("Updates…"), AutoSize = true };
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
            catch (Exception ex) { MessageBox.Show(this, ex.Message, Lang.T("Cannot open"), MessageBoxButtons.OK, MessageBoxIcon.Warning); }
        }
    }
}
