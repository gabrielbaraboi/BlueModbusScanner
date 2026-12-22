using System;
using System.Collections.Generic;
using System.Drawing;
using System.Text;
using System.Windows.Forms;

namespace ModbusScanner
{
    public partial class MainForm
    {
        LogBox tbTraffic;
        CheckBox chkTraffic, chkTrafficPause, chkTrafficDecode;
        readonly DecodeContext trafficCtx = new DecodeContext();
        Label lblStats;
        readonly List<string> trafficQueue = new List<string>();
        readonly object trafficLock = new object();
        int droppedLines;
        const int MaxQueue = 5000;

        TabPage BuildTrafficTab()
        {
            var page = new TabPage(Lang.T("Traffic")) { Padding = new Padding(6), UseVisualStyleBackColor = true };
            var t = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 3 };
            t.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            t.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
            t.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            page.Controls.Add(t);

            var bar = new FlowLayoutPanel { AutoSize = true, Dock = DockStyle.Fill, WrapContents = false };
            chkTraffic = new CheckBox { Text = Lang.T("Record traffic"), AutoSize = true, Checked = true, Margin = new Padding(3, 7, 10, 0) };
            chkTrafficPause = new CheckBox { Text = Lang.T("Pause display"), AutoSize = true, Margin = new Padding(3, 7, 10, 0) };
            chkTrafficDecode = new CheckBox { Text = Lang.T("Decode Modbus"), AutoSize = true, Checked = true, Margin = new Padding(3, 7, 10, 0) };
            var bClear = new Button { Text = Lang.T("Clear"), AutoSize = true };
            bClear.Click += (s, e) => tbTraffic.Clear();
            var bParse = new Button { Text = "→ Parser", AutoSize = true };
            bParse.Click += (s, e) => SendToParser(tbTraffic.SelectionLength > 0 ? tbTraffic.SelectedText : tbTraffic.Text);
            new ToolTip().SetToolTip(bParse, Lang.T("Sends the selected text (or all of it) to the Parser tab, with field-by-field details."));
            var bCopy = new Button { Text = Lang.T("Copy all"), AutoSize = true };
            bCopy.Click += (s, e) => { if (tbTraffic.TextLength > 0) try { Clipboard.SetText(tbTraffic.AllText); } catch { } };
            var bReset = new Button { Text = Lang.T("Reset statistics"), AutoSize = true, Margin = new Padding(16, 3, 3, 3) };
            bReset.Click += (s, e) => { if (client != null) client.Stats.Reset(); RefreshStats(); };
            var bTest = new Button { Text = Lang.T("Line test…"), AutoSize = true, Margin = new Padding(16, 3, 3, 3) };
            bTest.Click += (s, e) => ShowLineTest();
            new ToolTip().SetToolTip(bTest, Lang.T("Reads the same register hundreds of times and tells how good the line is: errors, times, probable cause."));
            var bMap = new Button { Text = Lang.T("Link diagram…"), AutoSize = true };
            bMap.Click += (s, e) => ShowLinkMap();
            new ToolTip().SetToolTip(bMap, Lang.T("PC → adapter / gateway → devices, with the state of each: see where the link breaks."));
            bar.Controls.Add(chkTraffic); bar.Controls.Add(chkTrafficPause); bar.Controls.Add(chkTrafficDecode); bar.Controls.Add(bClear); bar.Controls.Add(bParse); bar.Controls.Add(bCopy); bar.Controls.Add(bReset); bar.Controls.Add(bTest); bar.Controls.Add(bMap);
            t.Controls.Add(bar, 0, 0);

            tbTraffic = new LogBox { Dock = DockStyle.Fill };
            t.Controls.Add(tbTraffic, 0, 1);

            lblStats = new Label { AutoSize = true, Margin = new Padding(0, 6, 0, 0), Font = new Font("Consolas", 9.5f) };
            t.Controls.Add(lblStats, 0, 2);
            return page;
        }

        // called from any thread
        void OnTraffic(bool tx, byte[] data, string note)
        {
            CountTraffic(tx, data, note);   // 1.17: TX / RX, also with recording off
            if (chkTraffic == null || !chkTraffic.Checked) return;
            string line = DateTime.Now.ToString("HH:mm:ss.fff") + (tx ? "  TX  " : "  RX  ") + Codec.Hex(data) + (note != null ? "    ← " + note : "");
            string dec = null;
            if (chkTrafficDecode.Checked && data.Length > 0)
            {
                try
                {
                    var sb = new StringBuilder();
                    lock (trafficCtx)
                        foreach (var f in MbDecoder.Decode(data, FrameProto.Auto, tx, trafficCtx))
                            sb.Append("               ↳ ").Append(f.Summary).Append("\r\n");
                    dec = sb.ToString();
                }
                catch { }
            }
            lock (trafficLock)
            {
                if (trafficQueue.Count >= MaxQueue) { droppedLines++; return; }
                trafficQueue.Add(dec != null && dec.Length > 0 ? line + "\r\n" + dec.TrimEnd() : line);
            }
        }

        void FlushTraffic()
        {
            if (tbTraffic == null) return;
            string[] lines;
            int dropped;
            lock (trafficLock)
            {
                if (chkTrafficPause.Checked || trafficQueue.Count == 0) return;
                lines = trafficQueue.ToArray();
                trafficQueue.Clear();
                dropped = droppedLines; droppedLines = 0;
            }
            var sb = new StringBuilder();
            foreach (var l in lines) sb.Append(l).Append("\r\n");
            if (dropped > 0) sb.Append("… ").Append(dropped).Append(Lang.T(" lines skipped (traffic too fast)\r\n"));
            tbTraffic.AppendLog(sb.ToString(), 600000, 300000);
        }

        void RefreshStats()
        {
            if (lblStats == null) return;
            var c = client;
            if (c == null) { lblStats.Text = Lang.T("Statistics: not connected"); return; }
            var s = c.Stats;
            double pct = s.Requests > 0 ? 100.0 * s.Ok / s.Requests : 0;
            lblStats.Text = string.Format(Lang.T("Requests: {0}   OK: {1} ({2:0.0}%)   Timeout: {3}   CRC: {4}   Exceptions: {5}   Other errors: {6}"),
                s.Requests, s.Ok, pct, s.Timeouts, s.CrcErrors, s.Exceptions, s.Other);
        }
    }
}
