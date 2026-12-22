using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Globalization;
using System.Text;
using System.Threading;
using System.Windows.Forms;

namespace ModbusScanner
{
    // F6: line test – N reads of the same register, one after another, then errors, times and a verdict.
    // Uses the main connection and the existing read functions; cyclic reading is paused meanwhile.
    class LineTestResult
    {
        public int Sent, Ok, Timeouts, Corrupt, Exceptions, Other, Timeout;
        public byte LastException; public string LastOther = "";
        public bool Serial, Stopped, Dropped;
        public readonly List<double> Times = new List<double>();

        public int Answered { get { return Ok + Exceptions; } }
        public int Bad { get { return Timeouts + Corrupt + Other; } }
        public double Percent(int n) { return Sent > 0 ? 100.0 * n / Sent : 0; }
        public double Min { get { double m = double.MaxValue; foreach (var t in Times) m = Math.Min(m, t); return Times.Count > 0 ? m : 0; } }
        public double Max { get { double m = 0; foreach (var t in Times) m = Math.Max(m, t); return m; } }
        public double Avg { get { double s = 0; foreach (var t in Times) s += t; return Times.Count > 0 ? s / Times.Count : 0; } }
        public double P95
        {
            get
            {
                if (Times.Count == 0) return 0;
                var l = new List<double>(Times); l.Sort();
                return l[Math.Min(l.Count - 1, (int)Math.Ceiling(l.Count * 0.95) - 1)];
            }
        }

        // recommended timeout: 3 times the slowest response, rounded to 50 ms, at least 100
        public int SuggestedTimeout { get { return Math.Max(100, (int)Math.Ceiling(Max * 3 / 50) * 50); } }

        // level: 0 = good, 1 = attention, 2 = bad
        public string Verdict(out int level)
        {
            level = 2;
            if (Sent == 0) return Lang.T("No request sent.");
            if (Dropped) return Lang.T("The link dropped during the test: ") + LastOther + Lang.T(". Check ") + (Serial ? Lang.T("the USB adapter / COM port.") : Lang.T("the network or the gateway."));
            if (Answered == 0 && Corrupt == 0)
                return Other > 0 && Timeouts == 0 ? Lang.T("No good response: ") + LastOther
                    : Lang.T("The ID does not respond at all. ") + (Serial ? Lang.T("Check the ID, the speed and parity, the A / B wires (possibly swapped) and the device's power supply.") : Lang.T("Check the ID and, if it is a gateway, its settings on the RS485 side."));
            if (Corrupt > 0 && Percent(Corrupt) >= 50)
                return Lang.T("Almost everything that arrives is damaged. ") + (Serial ? Lang.T("Usually the speed or parity is wrong, or two devices have the same ID.") : Lang.T("Check the serial settings in the gateway and whether two devices have the same ID."));
            string note = Exceptions > 0 && Ok == 0 ? Lang.T(" The device responds with exception ") + LastException.ToString("X2") + Lang.T(" (the chosen register does not exist), but that is enough for the test: the line works.") : "";
            if (Bad == 0)
            {
                level = Max > Timeout * 0.7 ? 1 : 0;
                return level == 0 ? Lang.T("Good line: no response lost.") + note
                    : Lang.T("No response lost, but the slowest one arrived at ") + Max.ToString("0") + Lang.T(" ms out of ") + Timeout + Lang.T(". Raise the timeout to ") + SuggestedTimeout + " ms." + note;
            }
            level = Percent(Bad) < 2 ? 1 : 2;
            if (Corrupt > 0)
                return Lang.T("Damaged responses (") + Percent(Corrupt).ToString("0.#") + " %). " + (Serial ? Lang.T("There is interference on the cable: check the shield, the 120 Ω terminators at the ends, the common ground and the distance from power cables.") : Lang.T("Interference on RS485, beyond the gateway: check the shield, the terminator and the common ground.")) + note;
            if (Times.Count > 0 && Max > Timeout * 0.7)
                return Lang.T("Timeout too small: good responses take up to ") + Max.ToString("0") + Lang.T(" ms out of ") + Timeout + Lang.T(". Raise it to ") + SuggestedTimeout + Lang.T(" ms and repeat the test.") + note;
            return Lang.T("Lost responses (") + Percent(Bad).ToString("0.#") + Lang.T(" %), although the device responds quickly (max ") + Max.ToString("0") + Lang.T(" ms). It is not the timeout: check ") + (Serial ? Lang.T("the contacts, the terminator and whether there is another master on the line.") : Lang.T("the network, the gateway or another master on the same line.")) + note;
        }
    }

    public partial class MainForm
    {
        LineTestForm lineTest;

        void ShowLineTest()
        {
            if (!Connected) { Notify(Lang.T("Connect first: the test uses the main connection."), Lv.Warn, false); return; }
            if (lineTest == null || lineTest.IsDisposed) { lineTest = new LineTestForm(this); lineTest.Show(this); }
            else lineTest.Activate();
        }

        // runs on another thread; progress is called after every request, stop = stopped by the user
        internal static LineTestResult RunLineTest(ModbusClient c, bool serial, byte id, Area area, int addr, int count, int n, Func<bool> stop, Action<LineTestResult> progress)
        {
            var r = new LineTestResult { Serial = serial, Timeout = c.T.Timeout };
            int lost = 0;
            for (int i = 0; i < n; i++)
            {
                if (stop()) { r.Stopped = true; break; }
                lock (c.Sync)   // the measured time does not include waiting for other requests
                {
                    var sw = Stopwatch.StartNew();
                    try
                    {
                        if (AreaInfo.IsBit(area)) c.ReadBits(id, area, addr, count); else c.ReadRegs(id, area, addr, count);
                        r.Times.Add(sw.Elapsed.TotalMilliseconds); r.Ok++; lost = 0;
                    }
                    catch (ModbusException ex)
                    {
                        lost = 0;
                        // 0A / 0B: the gateway responded, not the device
                        if (ex.Code == 10 || ex.Code == 11) r.Timeouts++;
                        else { r.Times.Add(sw.Elapsed.TotalMilliseconds); r.Exceptions++; r.LastException = ex.Code; }
                    }
                    catch (CrcException) { r.Corrupt++; lost = 0; }
                    catch (TimeoutException ex) { if (ex.Message.IndexOf("incomplet", StringComparison.Ordinal) >= 0) r.Corrupt++; else r.Timeouts++; lost = 0; }
                    catch (Exception ex) { r.Other++; r.LastOther = ex.Message; lost++; }
                    r.Sent++;
                }
                if (progress != null) progress(r);
                if (lost >= 5) { r.Dropped = true; break; }
            }
            return r;
        }

        class LineTestForm : AppForm
        {
            readonly MainForm main;
            internal readonly NumericUpDown nId, nCount, nReq; internal readonly TextBox tbAddr; internal readonly ComboBox cbArea;
            internal readonly Button bRun, bCopy; readonly ProgressBar pb; readonly Label lNums, lVerdict;
            volatile bool stop; internal bool Running; bool resumePoll;
            internal LineTestResult Last;

            public LineTestForm(MainForm main)
            {
                this.main = main;
                Text = Lang.T("Line test");
                Font = new Font("Segoe UI", 9.5f); AutoScaleMode = AutoScaleMode.Dpi;
                FormBorderStyle = FormBorderStyle.FixedDialog; StartPosition = FormStartPosition.CenterParent; ShowInTaskbar = false; MinimizeBox = MaximizeBox = false;
                var t = new TableLayoutPanel { ColumnCount = 1, AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink, Padding = new Padding(14, 12, 14, 12) };
                t.Controls.Add(new Label { AutoSize = true, MaximumSize = new Size(620, 0), Margin = new Padding(0, 0, 0, 8), ForeColor = Ui.Muted,
                    Text = Lang.T("Reads the same register many times, as fast as possible, and tells how good the line is. Writes nothing. Cyclic reading is paused during the test.") });
                var bar = new FlowLayoutPanel { AutoSize = true, WrapContents = false, Margin = new Padding(0, 0, 0, 2) };
                nId = new NumericUpDown { Minimum = 1, Maximum = 255, Width = 55 };
                cbArea = Ui.AreaCombo(false);
                tbAddr = new TextBox { Width = 65, Margin = new Padding(3, 4, 3, 3) };
                nCount = new NumericUpDown { Minimum = 1, Maximum = 125, Width = 55 };
                nReq = new NumericUpDown { Minimum = 10, Maximum = 10000, Value = 200, Increment = 100, Width = 70 };
                bar.Controls.Add(Lbl("Slave ID:")); bar.Controls.Add(nId);
                bar.Controls.Add(cbArea);
                bar.Controls.Add(Lbl(Lang.T("Address:"))); bar.Controls.Add(tbAddr);
                t.Controls.Add(bar);
                var bar2 = new FlowLayoutPanel { AutoSize = true, WrapContents = false, Margin = new Padding(0, 0, 0, 8) };
                bar2.Controls.Add(Lbl(Lang.T("Registers per request:"))); bar2.Controls.Add(nCount);
                bar2.Controls.Add(Lbl(Lang.T("Requests:"))); bar2.Controls.Add(nReq);
                bRun = new Button { Text = Lang.T("Start the test"), AutoSize = true, Margin = new Padding(14, 1, 3, 3) };
                bRun.Click += (s, e) => { if (Running) stop = true; else Run(); };
                bar2.Controls.Add(bRun);
                t.Controls.Add(bar2);
                pb = new ProgressBar { Width = 620, Height = 10, Margin = new Padding(0, 0, 0, 8) };
                t.Controls.Add(pb);
                lNums = new Label { AutoSize = false, Size = new Size(620, 96), Font = new Font("Consolas", 9.75f), Margin = new Padding(0, 0, 0, 6), Text = "" };
                t.Controls.Add(lNums);
                lVerdict = new Label { AutoSize = false, Size = new Size(620, 62), Font = new Font("Segoe UI", 10f, FontStyle.Bold), Margin = new Padding(0, 0, 0, 6) };
                t.Controls.Add(lVerdict);
                var btns = new FlowLayoutPanel { AutoSize = true, WrapContents = false, Margin = new Padding(0) };
                bCopy = new Button { Text = Lang.T("Copy result"), AutoSize = true, Enabled = false };
                bCopy.Click += (s, e) => { try { Clipboard.SetText(Report()); } catch { } };
                var bClose = new Button { Text = Lang.T("Close"), AutoSize = true };
                bClose.Click += (s, e) => Close();
                btns.Controls.Add(bCopy); btns.Controls.Add(bClose);
                t.Controls.Add(btns);
                Controls.Add(t);
                CancelButton = bClose;
                Ui.Fit(this, t);
                Theme.MarkPrimary(bRun, Theme.Go);

                var tag = main.SelectedTag();
                if (tag != null && tag.Slave == 0) tag = null;
                nId.Value = tag != null ? tag.Slave : Math.Max(1, Math.Min(255, main.lastSlave));
                Ui.Select(cbArea, tag != null ? tag.Area : Area.HoldingRegister);
                tbAddr.Text = (tag != null ? tag.Address : 0).ToString(CultureInfo.InvariantCulture);
                nCount.Value = tag != null ? tag.Words : 1;
                FormClosing += (s, e) => stop = true;
            }

            internal void Run()
            {
                var c = main.client;
                if (c == null) { Verdict(Lang.T("You are not connected."), Ui.Err); return; }
                if (main.scanning || main.scan != null) { Verdict(Lang.T("A search is running on the same connection. Stop it or wait for it to finish."), Ui.Warn); return; }
                int addr, cnt = (int)nCount.Value;
                if (!Ui.ParseAddr(tbAddr.Text, out addr) || addr + cnt > 65536) { Verdict(Lang.T("Address: a number 0…65535 (or hex 0x…)."), Ui.Err); return; }
                byte id = (byte)nId.Value; var area = Ui.Get<Area>(cbArea); int n = (int)nReq.Value;
                bool serial = main.connSettings != null && main.connSettings.Type == Conn.Rtu;
                resumePoll = main.poller.Running;
                if (resumePoll) main.StopPolling();
                stop = false; Running = true; Last = null;
                bRun.Text = Lang.T("Stop the test"); bCopy.Enabled = false;
                pb.Maximum = n; pb.Value = 0;
                Verdict(Lang.T("Testing…"), Ui.Muted);
                long lastUi = 0; var clock = Stopwatch.StartNew();
                ThreadPool.QueueUserWorkItem(_ =>
                {
                    var r = RunLineTest(c, serial, id, area, addr, cnt, n, () => stop || main.client != c, x =>
                    {
                        if (clock.ElapsedMilliseconds - lastUi < 150) return;
                        lastUi = clock.ElapsedMilliseconds;
                        int sent = x.Sent; string s = Numbers(x);
                        try { BeginInvoke((Action)(() => { if (!Running) return; pb.Value = Math.Min(pb.Maximum, sent); lNums.Text = s; })); } catch { }
                    });
                    try { main.BeginInvoke((Action)(() => Finish(r, c))); } catch { }
                });
            }

            void Finish(LineTestResult r, ModbusClient c)
            {
                Running = false; Last = r;
                if (resumePoll && main.client == c && !main.poller.Running) main.StartPolling();
                int level;
                var v = r.Verdict(out level);
                main.Notify(Lang.T("Line test, ID ") + nId.Value + ": " + r.Ok + " / " + r.Sent + " OK. " + v, level == 0 ? Lv.Ok : level == 1 ? Lv.Warn : Lv.Error);
                if (IsDisposed) return;
                bRun.Text = Lang.T("Start the test"); bCopy.Enabled = r.Sent > 0;
                pb.Value = Math.Min(pb.Maximum, r.Sent);
                lNums.Text = Numbers(r);
                Verdict((r.Stopped ? Lang.T("Stopped after ") + Ui.Count(r.Sent, Lang.T("request"), Lang.T("requests")) + ". " : "") + v, level == 0 ? Ui.Ok : level == 1 ? Ui.Warn : Ui.Err);
            }

            void Verdict(string s, Color col) { lVerdict.Text = s; lVerdict.ForeColor = col; }

            static string Numbers(LineTestResult r)
            {
                var sb = new StringBuilder();
                sb.Append(Lang.T("Requests    ")).Append(r.Sent).Append("      OK ").Append(r.Ok).Append("  (").Append(r.Percent(r.Ok).ToString("0.0")).Append(" %)\r\n");
                sb.Append(Lang.T("Lost        timeout ")).Append(r.Timeouts).Append(Lang.T("   damaged / CRC ")).Append(r.Corrupt).Append(Lang.T("   other ")).Append(r.Other).Append("\r\n");
                sb.Append(Lang.T("Exceptions  ")).Append(r.Exceptions).Append(r.Exceptions > 0 ? Lang.T("  (code ") + r.LastException.ToString("X2") + ")" : "").Append("\r\n");
                if (r.Times.Count > 0)
                    sb.Append(Lang.T("Response    min ")).Append(r.Min.ToString("0")).Append(Lang.T("   average ")).Append(r.Avg.ToString("0")).Append(Lang.T("   95 % under ")).Append(r.P95.ToString("0")).Append("   max ").Append(r.Max.ToString("0")).Append(" ms\r\n");
                sb.Append("Timeout     ").Append(r.Timeout).Append(" ms");
                return sb.ToString();
            }

            internal string Report()
            {
                if (Last == null) return "";
                int level;
                return Lang.T("Line test – ") + DateTime.Now.ToString("dd.MM.yyyy HH:mm") + "\r\n" + main.connDescription + ", ID " + nId.Value + ", " + cbArea.Text + " " + tbAddr.Text + " × " + nCount.Value + "\r\n"
                    + Numbers(Last) + "\r\n" + Last.Verdict(out level) + "\r\n";
            }
        }
    }
}
