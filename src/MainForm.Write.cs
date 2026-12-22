using System;
using System.Collections.Generic;
using System.Drawing;
using System.Globalization;
using System.Text;
using System.Threading;
using System.Windows.Forms;

namespace ModbusScanner
{
    // Writing straight from the table: type in the Value column and press Enter (with several rows selected: to all).
    public partial class MainForm
    {
        bool confirmWrites = true;   // “Do not ask again” lasts only until the application closes

        class WriteOp
        {
            public Tag Tag; public ushort[] Words; public bool Coil; public bool On; public string Shown;
        }

        internal static bool TryParseOnOff(string s, out bool on)
        {
            s = Norm((s ?? "").Trim());
            switch (s)
            {
                case "1": case "on": case "da": case "true": case "pornit": case "porneste": case "inchis": on = true; return true;
                case "0": case "off": case "nu": case "false": case "oprit": case "opreste": case "deschis": on = false; return true;
            }
            on = false; return false;
        }

        void WriteInline(List<Tag> targets, string text)
        {
            if (WriteRefused()) return;
            if (client == null) { Notify(Lang.T("Connect to write a value."), Lv.Warn, false); return; }
            text = (text ?? "").Trim();
            if (text.Length == 0) return;
            var ops = new List<WriteOp>();
            var errors = new List<string>();
            foreach (var t in targets)
            {
                if (!AreaInfo.Writable(t.Area)) continue;
                if (t.Area == Area.Coil)
                {
                    bool on;
                    if (!TryParseOnOff(text, out on)) { errors.Add(t.DisplayName + Lang.T(": for a coil write 1 / 0 (or ON / OFF)")); continue; }
                    ops.Add(new WriteOp { Tag = t, Coil = true, On = on, Shown = on ? "ON" : "OFF" });
                }
                else
                {
                    string err;
                    var w = Scaling.Encode(t, text, out err);   // B7: also with a range (0…27648 → 0…10)
                    if (w == null) { errors.Add(t.DisplayName + ": " + err); continue; }
                    ops.Add(new WriteOp { Tag = t, Words = w, Shown = text });
                }
            }
            if (errors.Count > 0)
            {
                MessageBox.Show(this, Lang.T("Cannot write “") + text + "”:\n\n" + string.Join("\n", errors.ToArray()), Lang.T("Write"), MessageBoxButtons.OK, MessageBoxIcon.Warning);
                return;
            }
            if (ops.Count == 0) { Notify(Lang.T("The selected rows are read-only (input register / discrete input)."), Lv.Warn, false); return; }
            RunWrites(ops);
        }

        void ToggleCoils()
        {
            if (WriteRefused()) return;
            if (client == null) return;
            var ops = new List<WriteOp>();
            foreach (var t in SelectedTags())
            {
                if (t.Area != Area.Coil) continue;
                if (!t.HasValue || t.Error) { Notify(Lang.T("Read the coils first, so their state is known."), Lv.Warn, false); return; }
                bool on = t.Value == 0;
                ops.Add(new WriteOp { Tag = t, Coil = true, On = on, Shown = on ? "ON" : "OFF" });
            }
            if (ops.Count > 0) RunWrites(ops);
        }

        void RunWrites(List<WriteOp> ops)
        {
            if (WriteRefused()) return;
            if (confirmWrites)
            {
                bool dontAsk;
                if (!ConfirmWrite(ops, out dontAsk)) return;
                if (dontAsk) confirmWrites = false;
            }
            var c = client;
            if (c == null) return;
            Notify(Lang.T("Writing…"), Lv.Info, false);
            string conn = connDescription;
            bool multi = WriteMulti;   // P7
            ThreadPool.QueueUserWorkItem(_ =>
            {
                var fails = new List<string>();
                var written = new List<PendingWrite>(); var failed = new List<Tag>();   // 1.17: the row confirms
                int ok = 0;
                foreach (var op in ops)
                {
                    var t = op.Tag;
                    string result;
                    try
                    {
                        if (op.Coil) { if (multi) c.WriteCoils(t.Slave, t.Address, new[] { op.On }); else c.WriteCoil(t.Slave, t.Address, op.On); }
                        else if (op.Words.Length == 1 && !multi) c.WriteReg(t.Slave, t.Address, op.Words[0]);
                        else c.WriteRegs(t.Slave, t.Address, op.Words);
                        ok++;
                        written.Add(new PendingWrite { Tag = t, Words = op.Words, Coil = op.Coil, On = op.On, Shown = op.Shown, At = DateTime.Now });
                        result = "OK";
                    }
                    catch (Exception ex)
                    {
                        fails.Add(t.DisplayName + " (" + AreaInfo.Short(t.Area) + " " + t.Address + " @" + t.Slave + "): " + ex.Message + WriteHint(ex, multi));
                        result = Lang.T("ERROR: ") + ex.Message;
                        failed.Add(t);
                    }
                    WriteLog.Add(conn, t.Slave, t.Area, t.Address, t.DisplayName, op.Shown + (t.Unit.Length > 0 && !IsEnumUnit(t.Unit) ? " " + t.Unit : ""), multi, op.Coil ? null : op.Words, op.On, result);
                }
                // read back, to show at once what stayed in the device
                if (ok > 0 && !poller.Running)
                {
                    var back = new List<Tag>();
                    foreach (var op in ops) back.Add(op.Tag);
                    try { poller.ReadTagsNow(back); } catch { }
                }
                try
                {
                    BeginInvoke((Action)(() =>
                    {
                        foreach (var t in failed) Flash(t, false);
                        ExpectWritten(written);
                        if (fails.Count == 0)
                            Notify(Lang.T("Wrote “") + ops[0].Shown + Lang.T("” to ") + (ops.Count == 1 ? ops[0].Tag.DisplayName + " (" + AreaInfo.Short(ops[0].Tag.Area) + " " + ops[0].Tag.Address + " @" + ops[0].Tag.Slave + ")" : ops.Count + Lang.T(" registers")));
                        else
                        {
                            Notify((ok > 0 ? Lang.T("Written ") + ok + ", " : "") + Lang.T("not written ") + fails.Count + ": " + fails[0] + (fails.Count > 1 ? " …" : ""), Lv.Error);
                            MessageBox.Show(this, (ok > 0 ? Lang.T("Written: ") + ok + ". " : "") + Lang.T("Not written:\n\n") + string.Join("\n", fails.ToArray()),
                                Lang.T("Write"), MessageBoxButtons.OK, MessageBoxIcon.Warning);
                        }
                    }));
                }
                catch { }
            });
        }

        bool ConfirmWrite(List<WriteOp> ops, out bool dontAsk)
        {
            dontAsk = false;
            var sb = new StringBuilder();
            int shown = 0;
            foreach (var op in ops)
            {
                if (shown++ >= 12) { sb.Append(Lang.T("… and ")).Append(ops.Count - 12).Append("\n"); break; }
                var t = op.Tag;
                sb.Append("• ").Append(t.DisplayName).Append("  —  ").Append(AreaInfo.Short(t.Area)).Append(' ').Append(t.Address)
                  .Append(" (").Append(Ui.Modicon(t.Area, t.Address)).Append(") @").Append(t.Slave).Append("  →  ").Append(op.Shown);
                sb.Append("   [").Append(WriteLog.Function(t.Area, WriteMulti, op.Coil ? null : op.Words, op.On)).Append(']');
                sb.Append("\n");
            }
            using (var f = new AppForm
            {
                Text = Lang.T("Confirm the write"), FormBorderStyle = FormBorderStyle.FixedDialog, StartPosition = FormStartPosition.CenterParent,
                MinimizeBox = false, MaximizeBox = false, ShowInTaskbar = false, Font = new Font("Segoe UI", 9.5f), AutoScaleMode = AutoScaleMode.Dpi
            })
            {
                var t = new TableLayoutPanel { ColumnCount = 1, AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink, Padding = new Padding(14) };
                t.Controls.Add(new Label { Text = Lang.T("You are writing to the device ") + (ops.Count == 1 ? Lang.T("1 value:") : ops.Count + Lang.T(" values:")), AutoSize = true, Font = new Font(f.Font, FontStyle.Bold), Margin = new Padding(0, 0, 0, 6) });
                t.Controls.Add(new Label { Text = sb.ToString().TrimEnd(), AutoSize = true, Font = new Font("Consolas", 9.5f), MaximumSize = new Size(760, 0), Margin = new Padding(0, 0, 0, 8) });
                var chk = new CheckBox { Text = Lang.T("Do not ask again until I close the application"), AutoSize = true, Margin = new Padding(0, 0, 0, 6) };
                t.Controls.Add(chk);
                var btns = new FlowLayoutPanel { FlowDirection = FlowDirection.RightToLeft, AutoSize = true, Dock = DockStyle.Fill, Margin = new Padding(0, 4, 0, 0) };
                var no = new Button { Text = Lang.T("Cancel"), AutoSize = true, DialogResult = DialogResult.Cancel };
                var yes = new Button { Text = Lang.T("Write##2"), AutoSize = true, DialogResult = DialogResult.OK };
                btns.Controls.Add(no); btns.Controls.Add(yes);
                t.Controls.Add(btns);
                f.Controls.Add(t);
                f.AcceptButton = yes; f.CancelButton = no;
                f.Load += (s, e) => { t.PerformLayout(); f.ClientSize = t.GetPreferredSize(Size.Empty); yes.Focus(); };
                if (f.ShowDialog(this) != DialogResult.OK) return false;
                dontAsk = chk.Checked;
                return true;
            }
        }
    }
}
