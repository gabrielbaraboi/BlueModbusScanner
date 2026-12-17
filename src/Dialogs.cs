using System;
using System.Collections.Generic;
using System.Drawing;
using System.Globalization;
using System.Threading;
using System.Windows.Forms;

namespace ModbusScanner
{
    class Item<T>
    {
        public T Value; public string Text;
        public Item(T v, string t) { Value = v; Text = t; }
        public override string ToString() { return Text; }
    }

    static class Ui
    {
        public static readonly Color Accent = Color.FromArgb(0, 102, 153);
        public static readonly Color Err = Color.FromArgb(190, 30, 30);
        public static readonly Color Ok = Color.FromArgb(30, 130, 60);
        public static readonly Color Muted = Color.FromArgb(105, 105, 105);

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
    }

    // ---------------- adaugare registre ----------------
    class AddDialog : Form
    {
        NumericUpDown nSlave, nCount;
        TextBox tAddr, tName;
        ComboBox cArea, cType, cOrder;
        Label lErr;
        public List<Tag> Result = new List<Tag>();

        public AddDialog(int slave, Area area, DataType type, WordOrder order)
        {
            Text = "Adaugă registre";
            Font = new Font("Segoe UI", 9.5f);
            AutoScaleMode = AutoScaleMode.Dpi;
            FormBorderStyle = FormBorderStyle.FixedDialog; MaximizeBox = false; MinimizeBox = false;
            StartPosition = FormStartPosition.CenterParent;

            var t = Ui.Form2Col();
            nSlave = new NumericUpDown { Minimum = 0, Maximum = 255, Value = Math.Max(0, Math.Min(255, slave)), Width = 80 };
            cArea = Ui.AreaCombo(false); Ui.Select(cArea, area);
            tAddr = new TextBox { Width = 110, Text = "0" };
            nCount = new NumericUpDown { Minimum = 1, Maximum = 2000, Value = 10, Width = 80 };
            cType = Ui.TypeCombo(); Ui.Select(cType, type == DataType.Bool ? DataType.Int16 : type);
            cOrder = Ui.OrderCombo(); Ui.Select(cOrder, order); cOrder.Width = 230;
            tName = new TextBox { Width = 200 };
            Ui.Row(t, "Slave ID:", nSlave);
            Ui.Row(t, "Zonă:", cArea);
            Ui.Row(t, "Adresă start (0-based):", tAddr);
            Ui.Row(t, "Câte elemente:", nCount);
            Ui.Row(t, "Tip de date:", cType);
            Ui.Row(t, "Ordine cuvinte:", cOrder);
            Ui.Row(t, "Nume (opțional):", tName);
            var hint = new Label { AutoSize = true, ForeColor = Ui.Muted, MaximumSize = new Size(380, 0), Margin = new Padding(0, 6, 0, 0),
                Text = "Adresa poate fi zecimală sau hex (0x…). La tipurile de 32/64 biți, adresele cresc din 2 în 2 / 4 în 4. Numele primește automat un număr dacă adaugi mai multe." };
            t.Controls.Add(hint); t.SetColumnSpan(hint, 2);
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

            EventHandler sync = (s, e) => { bool bit = AreaInfo.IsBit(Ui.Get<Area>(cArea)); cType.Enabled = !bit; cOrder.Enabled = !bit; };
            cArea.SelectedIndexChanged += sync; sync(null, null);
            Ui.Select(cOrder, Codec.Normalize(Ui.Get<DataType>(cType), order));
            Ui.FillOrders(cOrder, Ui.Get<DataType>(cType));
            cType.SelectedIndexChanged += (s, e) => Ui.FillOrders(cOrder, Ui.Get<DataType>(cType));
            ok.Click += (s, e) => Build();
        }

        void Build()
        {
            int addr;
            if (!Ui.ParseAddr(tAddr.Text, out addr)) { lErr.Text = "Adresă invalidă (0…65535)."; return; }
            var area = Ui.Get<Area>(cArea);
            var type = AreaInfo.IsBit(area) ? DataType.Bool : Ui.Get<DataType>(cType);
            int step = AreaInfo.IsBit(area) ? 1 : Codec.Words(type);
            int n = (int)nCount.Value;
            if (addr + (n - 1) * step + step - 1 > 65535) { lErr.Text = "Intervalul depășește adresa 65535."; return; }
            string baseName = tName.Text.Trim();
            for (int i = 0; i < n; i++)
            {
                var tg = new Tag { Slave = (byte)nSlave.Value, Area = area, Address = addr + i * step, Type = type, Order = Ui.Get<WordOrder>(cOrder) };
                tg.Name = baseName.Length == 0 ? tg.AutoName() : (n == 1 ? baseName : baseName + " " + (i + 1));
                Result.Add(tg);
            }
            DialogResult = DialogResult.OK;
        }
    }

    // ---------------- scriere ----------------
    class WriteDialog : Form
    {
        readonly Func<ModbusClient> getClient;
        NumericUpDown nSlave;
        TextBox tAddr, tVal, tScale;
        ComboBox cArea, cType, cOrder;
        RadioButton rOn, rOff;
        CheckBox chkMulti;
        Label lRes, lRegs;
        Button bWrite;
        Panel valPanel, coilPanel;

        public WriteDialog(Func<ModbusClient> getClient, Tag tag)
        {
            this.getClient = getClient;
            Text = "Scriere";
            Font = new Font("Segoe UI", 9.5f);
            AutoScaleMode = AutoScaleMode.Dpi;
            FormBorderStyle = FormBorderStyle.FixedDialog; MaximizeBox = false; MinimizeBox = false;
            StartPosition = FormStartPosition.CenterParent;

            var t = Ui.Form2Col();
            nSlave = new NumericUpDown { Minimum = 0, Maximum = 255, Value = 1, Width = 80 };
            cArea = Ui.AreaCombo(true);
            tAddr = new TextBox { Width = 110, Text = "0" };
            cType = Ui.TypeCombo();
            cOrder = Ui.OrderCombo(); cOrder.Width = 230;
            tScale = new TextBox { Width = 80, Text = "1" };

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

            Ui.Row(t, "Slave ID:", nSlave);
            Ui.Row(t, "Zonă:", cArea);
            Ui.Row(t, "Adresă (0-based):", tAddr);
            Ui.Row(t, "Tip de date:", cType);
            Ui.Row(t, "Ordine cuvinte:", cOrder);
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
                tScale.Text = tag.Scale.ToString("R", CultureInfo.InvariantCulture);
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
            Ui.FillOrders(cOrder, Ui.Get<DataType>(cType));
            cType.SelectedIndexChanged += (s, e) => { Ui.FillOrders(cOrder, Ui.Get<DataType>(cType)); Preview(); };
            cOrder.SelectedIndexChanged += (s, e) => Preview();
            tVal.TextChanged += (s, e) => Preview();
            tScale.TextChanged += (s, e) => Preview();
            sync(null, null);
            bWrite.Click += (s, e) => DoWrite();
            Shown += (s, e) => { if (tVal.Visible) { tVal.Focus(); tVal.SelectAll(); } };
        }

        double Scale()
        {
            double d;
            return Codec.TryParseNumber(tScale.Text, out d) && d != 0 ? d : 1;
        }

        ushort[] Words(out string err)
        {
            return Codec.Encode(Ui.Get<DataType>(cType), Ui.Get<WordOrder>(cOrder), Scale(), tVal.Text, out err);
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
            if (!Ui.ParseAddr(tAddr.Text, out addr)) { Show("Adresă invalidă.", false); return; }
            byte slave = (byte)nSlave.Value;
            var area = Ui.Get<Area>(cArea);
            bool multi = chkMulti.Checked;
            bool on = rOn.Checked;
            ushort[] words = null;
            if (!AreaInfo.IsBit(area))
            {
                string err;
                words = Words(out err);
                if (words == null) { Show(err, false); return; }
            }
            bWrite.Enabled = false;
            lRes.ForeColor = Ui.Muted; lRes.Text = "Se scrie…";
            ThreadPool.QueueUserWorkItem(_ =>
            {
                string msg; bool ok;
                try
                {
                    if (words == null)
                    {
                        if (multi) client.WriteCoils(slave, addr, new[] { on }); else client.WriteCoil(slave, addr, on);
                        msg = "Scris: coil " + addr + " = " + (on ? "ON" : "OFF") + (multi ? " (FC15)" : " (FC05)");
                    }
                    else
                    {
                        if (words.Length == 1 && !multi) client.WriteReg(slave, addr, words[0]); else client.WriteRegs(slave, addr, words);
                        msg = "Scris: " + words.Length + (words.Length == 1 ? " registru" : " registre") + " de la " + addr
                            + (words.Length == 1 && !multi ? " (FC06)" : " (FC16)");
                    }
                    ok = true;
                }
                catch (Exception ex) { msg = "Eroare: " + ex.Message; ok = false; }
                try { BeginInvoke(new Action(() => { Show(msg, ok); bWrite.Enabled = true; })); } catch { }
            });
        }

        void Show(string msg, bool ok)
        {
            lRes.Text = (ok ? "✓ " : "") + msg + "  (" + DateTime.Now.ToString("HH:mm:ss") + ")";
            lRes.ForeColor = ok ? Ui.Ok : Ui.Err;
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
    class AboutForm : Form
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
