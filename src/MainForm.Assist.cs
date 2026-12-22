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
    // 1.12 – help for the user:
    //  U5  “Read only”: no write leaves the application (table, Write window, coil, write frames from the Terminal)
    //  U3  F1 opens the manual at the section of the current tab
    //  U4  “Find the type from the value”: enter what the device display shows, the application lists the matching combinations
    public partial class MainForm
    {
        // ---------- U5: read only ----------

        CheckBox chkReadOnly;

        bool ReadOnlyMode { get { return chkReadOnly != null && chkReadOnly.Checked; } }

        void BuildReadOnlyToggle(Control bar)
        {
            chkReadOnly = new CheckBox { Text = Lang.T("Read only"), AutoSize = true, Margin = new Padding(16, 5, 0, 0), Padding = new Padding(4, 1, 4, 1) };
            new ToolTip { AutoPopDelay = 15000 }.SetToolTip(chkReadOnly, Lang.T("When checked, the application sends no writes: not from the table, not from the Write window,\nnot as Modbus write frames from the Terminal. Reading and searching work as before. Remembered after a restart."));
            chkReadOnly.CheckedChanged += (s, e) => ApplyReadOnly(true);
            bar.Controls.Add(chkReadOnly);
        }

        void ApplyReadOnly(bool tell)
        {
            bool on = ReadOnlyMode;
            ModbusClient.WritesBlocked = on;   // the last barrier, even if a write is already in progress
            chkReadOnly.Text = on ? Lang.T("🔒 Read only") : Lang.T("Read only");
            chkReadOnly.BackColor = on ? Theme.BrandBlack : Color.Transparent;
            chkReadOnly.ForeColor = on ? Color.White : Theme.Text;
            UpdateTitle(); UpdateNavStatus();
            if (tell) Notify(on ? Lang.T("Read only: writes are blocked until you uncheck it.") : Lang.T("Writes are allowed again."), on ? Lv.Info : Lv.Warn);
        }

        // true = the write is stopped (and the user is told why)
        bool WriteRefused()
        {
            if (!ReadOnlyMode) return false;
            Notify(Lang.T("Nothing was written: “Read only” is checked (in Read / write, next to the filter)."), Lv.Warn);
            return true;
        }

        static bool IsWriteFc(int fc) { return fc == 5 || fc == 6 || fc == 15 || fc == 16 || fc == 21 || fc == 22 || fc == 23; }

        // a frame sent from the Terminal: RTU with a good CRC, Modbus TCP or ASCII, with a write function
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

        // ---------- U3: F1 = the manual, at the tab's section ----------

        internal static string ManualUrl(string path, int page) { return new Uri(path).AbsoluteUri + "#page=" + page; }

        internal void ShowManual(int tab)
        {
            var path = AboutForm.ManualPath;
            if (!File.Exists(path))
            {
                Notify(Lang.T("Cannot find the manual next to the application (") + AboutForm.ManualFile + ").", Lv.Warn, false);
                return;
            }
            int page = ManualPages.PageFor(tab);
            string where = Lang.T("section ") + ManualPages.SectionFor(tab) + Lang.T(", page ") + page;
            // a PDF reader started directly does not get the page; a browser does
            string arg = "\"" + ManualUrl(path, page) + "\"";
            foreach (var exe in new[] { "msedge.exe", "chrome.exe" })
                try { Process.Start(new ProcessStartInfo(exe, arg) { UseShellExecute = true }); Notify(Lang.T("Manual: ") + where + ".", Lv.Info, false); return; }
                catch { }
            try { Process.Start(path); Notify(Lang.T("The manual was opened. For this tab: ") + where + ".", Lv.Info, false); }
            catch (Exception ex) { Notify(Lang.T("Cannot open the manual: ") + ex.Message, Lv.Warn, false); }
        }

        // ---------- U4: the type from the displayed value ----------

        internal class TypeGuess
        {
            public int Address; public DataType Type; public WordOrder Order; public double Scale;
            public double Value; public string Text; public double Diff, Score; public ushort[] Raw;
        }

        // regs = the registers read, from address first; target = what the device shows; tol = accepted relative deviation (0.01 = 1 %)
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
                        // for positive values INT and UINT are the same: keep one (the current one or UINT)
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
                            // a CDAB float followed by an empty register looks like a “cut” ABCD, shifted by 1 (231.7 → 231)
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

        // reads the register and its neighbours; if the device does not have all addresses, tries fewer and fewer
        static ushort[] ReadAround(ModbusClient c, Tag t, out int first)
        {
            Exception last = null;
            foreach (var w in new[] { new[] { -2, 8 }, new[] { 0, 4 }, new[] { 0, 2 }, new[] { 0, 1 } })
            {
                first = Math.Max(0, t.Address + w[0]);
                int n = Math.Min(65536 - first, t.Address + w[0] + w[1] - first);
                try { return c.ReadRegs(t.Slave, t.Area, first, n); }
                catch (ModbusException ex) { last = ex; }     // missing address: fewer registers
                catch (TimeoutException ex) { last = ex; }   // some devices stay silent instead of returning an exception
            }
            first = t.Address;
            throw last;
        }

        void ShowTypeFinder()
        {
            var sel = SelectedTags();
            if (sel.Count != 1) { Notify(Lang.T("Select a single row, the one with the register you are looking for."), Lv.Warn, false); return; }
            var t = sel[0];
            if (AreaInfo.IsBit(t.Area)) { Notify(Lang.T("For a coil / discrete input there is nothing to guess: the value is 0 or 1."), Lv.Warn, false); return; }
            if (!Connected && t.Raw == null) { Notify(Lang.T("Connect first, so the register can be read."), Lv.Warn, false); return; }
            using (var f = new TypeFinderForm(this, t)) f.ShowDialog(this);
        }

        void ApplyGuess(Tag t, TypeGuess g)
        {
            PushUndo(Lang.T("Type from value – ") + t.DisplayName);
            Scaling.ClearRange(t);
            t.Address = g.Address; t.Type = g.Type; t.Order = g.Order; t.Scale = g.Scale;
            t.Raw = g.Raw; t.Value = g.Value; t.ValueText = g.Text; t.HasValue = true; t.Error = false;
            t.ResetMinMax();
            RebuildKeepSelection(new List<Tag> { t });
            Notify(t.DisplayName + Lang.T(": address ") + t.Address + ", " + Codec.Name(t.Type) + " " + Codec.OrderLabel(t.Type, t.Order) + (t.Scale != 1 ? Lang.T(", scale ") + Codec.Fmt(t.Scale) : "") + " = " + t.ValueText + Lang.T("  (Ctrl+Z = undo)"));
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
                Text = Lang.T("Find the type from the value");
                Font = new Font("Segoe UI", 9.5f); AutoScaleMode = AutoScaleMode.Dpi;
                StartPosition = FormStartPosition.CenterParent; ShowInTaskbar = false; MinimizeBox = MaximizeBox = false;
                Size = new Size(800, 460); MinimumSize = new Size(620, 340);
                var t = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 5, Padding = new Padding(12, 10, 12, 10) };
                t.RowStyles.Add(new RowStyle(SizeType.AutoSize)); t.RowStyles.Add(new RowStyle(SizeType.AutoSize)); t.RowStyles.Add(new RowStyle(SizeType.Percent, 100)); t.RowStyles.Add(new RowStyle(SizeType.AutoSize)); t.RowStyles.Add(new RowStyle(SizeType.AutoSize));
                t.Controls.Add(new Label { AutoSize = true, Margin = new Padding(0, 0, 0, 8), MaximumSize = new Size(750, 0),
                    Text = Lang.T("Enter the value from the device's display (or its software). Register ") + AreaInfo.Short(tag.Area) + " " + tag.Address + Lang.T(" of ID ") + tag.Slave + Lang.T(" and its neighbours are read, and you see which type, order and scale give that value.") }, 0, 0);
                var bar = new FlowLayoutPanel { AutoSize = true, Dock = DockStyle.Fill, WrapContents = false, Margin = new Padding(0, 0, 0, 6) };
                bar.Controls.Add(Lbl(Lang.T("Value on the device:")));
                tbVal = new TextBox { Width = 120, Margin = new Padding(3, 4, 3, 3) };
                bar.Controls.Add(tbVal);
                bar.Controls.Add(Lbl(Lang.T("Tolerance:")));
                cbTol = Ui.Combo(90);
                cbTol.Items.Add(new Item<double>(0.001, "0,1 %")); cbTol.Items.Add(new Item<double>(0.01, "1 %")); cbTol.Items.Add(new Item<double>(0.05, "5 %"));
                cbTol.SelectedIndex = 1;
                new ToolTip().SetToolTip(cbTol, Lang.T("How much it may differ: the value moves between looking and reading. For fast-changing values choose 5 %."));
                bar.Controls.Add(cbTol);
                bFind = new Button { Text = Lang.T("Find"), AutoSize = true, Margin = new Padding(12, 2, 3, 3) };
                bFind.Click += (s, e) => Find();
                bar.Controls.Add(bFind);
                t.Controls.Add(bar, 0, 1);
                list = new ListView { Dock = DockStyle.Fill, View = View.Details, FullRowSelect = true, GridLines = true, HideSelection = false, MultiSelect = false };
                list.Columns.Add(Lang.T("Value"), 130, HorizontalAlignment.Right); list.Columns.Add(Lang.T("Type"), 80); list.Columns.Add(Lang.T("Order"), 80); list.Columns.Add(Lang.T("Scale"), 65, HorizontalAlignment.Right);
                list.Columns.Add(Lang.T("Address"), 130); list.Columns.Add(Lang.T("Deviation"), 80, HorizontalAlignment.Right); list.Columns.Add(Lang.T("Raw (hex)"), 160);
                list.SelectedIndexChanged += (s, e) => bApply.Enabled = Selected != null;
                list.DoubleClick += (s, e) => Apply();
                t.Controls.Add(list, 0, 2);
                lInfo = new Label { AutoSize = true, ForeColor = Ui.Muted, Margin = new Padding(0, 6, 0, 0), MaximumSize = new Size(750, 0), Text = Lang.T("The first row is the most likely. Choose a value other than 0, with as many digits as possible.") };
                t.Controls.Add(lInfo, 0, 3);
                var btns = new FlowLayoutPanel { AutoSize = true, Dock = DockStyle.Fill, FlowDirection = FlowDirection.RightToLeft, WrapContents = false, Margin = new Padding(0, 6, 0, 0) };
                var bClose = new Button { Text = Lang.T("Close"), AutoSize = true, DialogResult = DialogResult.Cancel };
                bApply = new Button { Text = Lang.T("Apply to row"), AutoSize = true, Enabled = false };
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
                if (!Codec.TryParseNumber(tbVal.Text.Trim(), out target)) { Info(Lang.T("Enter a number, for example 230.4."), Ui.Err); tbVal.Focus(); return; }
                if (target == 0) { Info(Lang.T("0 matches any empty register. Pick a moment when the device shows another value."), Ui.Err); return; }
                double tol = Ui.Get<double>(cbTol);
                var c = main.client;
                Busy = true; bFind.Enabled = false;
                Info(Lang.T("Reading…"), Ui.Muted);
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
                if (regs == null) { Info(Lang.T("Could not read the register: ") + err, Ui.Err); return; }
                var res = GuessTypes(regs, first, tag.Address, target, tol, tag.Type);
                foreach (var g in res)
                {
                    int off = g.Address - tag.Address;
                    var hex = new List<string>(); foreach (var w in g.Raw) hex.Add(w.ToString("X4"));
                    var it = new ListViewItem(new[] { g.Text, Codec.Name(g.Type), Codec.OrderLabel(g.Type, g.Order), Codec.Fmt(g.Scale),
                        g.Address + (off == 0 ? "" : "  (" + (off > 0 ? "+" : "−") + Math.Abs(off) + ")"), (g.Diff * 100).ToString("0.00", CultureInfo.CurrentCulture) + " %", string.Join(" ", hex.ToArray()) }) { Tag = g };
                    list.Items.Add(it);
                }
                string src = old ? (err != null ? Lang.T("The read failed (") + err + Lang.T("); the last value read was used. ") : Lang.T("Not connected: the last value read was used. ")) : "";
                if (res.Count == 0) { Info(src + Lang.T("No combination gives ") + Codec.Fmt(target) + Lang.T(". Try the 5 % tolerance, or the value is in another register (Find registers)."), Ui.Warn); return; }
                list.Items[0].Selected = true; list.Items[0].Focused = true;
                Info(src + (res.Count == 1 ? Lang.T("A single match.") : res.Count + Lang.T(" matches, the most likely first. If in doubt, search again when the device shows another value.")), old ? Ui.Warn : Ui.Ok);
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
