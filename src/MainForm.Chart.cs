using System;
using System.Collections.Generic;
using System.Drawing;
using System.Globalization;
using System.IO;
using System.Text;
using System.Windows.Forms;

namespace ModbusScanner
{
    public partial class MainForm
    {
        ChartPanel chart;
        ComboBox cbWindow;
        CheckBox chkZones, chkPause, chkComma, chkLogChartOnly;
        TextBox tbLogFile;
        NumericUpDown nLogEvery;
        Button btnLog;
        Label lblLog;
        readonly Dictionary<Tag, Series> seriesByTag = new Dictionary<Tag, Series>();

        StreamWriter logWriter;
        Tag[] logTags;
        DateTime lastLog;
        long logRows;

        TabPage BuildChartTab()
        {
            var page = new TabPage(Lang.T("Chart and logging")) { Padding = new Padding(6), UseVisualStyleBackColor = true };
            var t = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 2, RowCount = 1 };
            t.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            t.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 294));
            page.Controls.Add(t);

            chart = new ChartPanel { Dock = DockStyle.Fill, Margin = new Padding(0, 0, 6, 0) };
            var chartBorder = new Panel { Dock = DockStyle.Fill, BorderStyle = BorderStyle.FixedSingle, Margin = new Padding(0, 0, 6, 0) };
            chartBorder.Controls.Add(chart);
            t.Controls.Add(chartBorder, 0, 0);

            var side = new FlowLayoutPanel { Dock = DockStyle.Fill, FlowDirection = FlowDirection.TopDown, WrapContents = false, AutoScroll = true };
            t.Controls.Add(side, 1, 0);

            var gChart = new GroupBox { Text = Lang.T("Chart"), AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink, MinimumSize = new Size(262, 0), Padding = new Padding(6) };
            var fc = new FlowLayoutPanel { Location = new Point(8, 20), FlowDirection = FlowDirection.TopDown, AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink, WrapContents = false };
            gChart.Controls.Add(fc);
            fc.Controls.Add(new Label { Text = Lang.T("Time window:"), AutoSize = true });
            cbWindow = Ui.Combo(150);
            foreach (var w in new[] { new Item<int>(30, Lang.T("30 seconds")), new Item<int>(60, Lang.T("1 minute")), new Item<int>(300, Lang.T("5 minutes")), new Item<int>(900, Lang.T("15 minutes")), new Item<int>(3600, Lang.T("1 hour")), new Item<int>(4 * 3600, Lang.T("4 hours")), new Item<int>(12 * 3600, Lang.T("12 hours")), new Item<int>(24 * 3600, Lang.T("1 day")), new Item<int>(7 * 24 * 3600, Lang.T("7 days")) })
                cbWindow.Items.Add(w);
            cbWindow.SelectedIndex = 1;
            cbWindow.SelectedIndexChanged += (s, e) => { chart.Window = TimeSpan.FromSeconds(Ui.Get<int>(cbWindow)); chart.ResetView(); };
            fc.Controls.Add(cbWindow);
            chkPause = new CheckBox { Text = Lang.T("Pause"), AutoSize = true, Margin = new Padding(3, 3, 12, 3) };
            chkPause.CheckedChanged += (s, e) => chart.SetPaused(chkPause.Checked);
            new ToolTip().SetToolTip(chkPause, Lang.T("Freezes the chart so you can study it. Reading continues."));
            var checks = new FlowLayoutPanel { AutoSize = true, WrapContents = false, Margin = new Padding(0, 5, 0, 0) };
            checks.Controls.Add(chkPause); fc.Controls.Add(checks);
            chkZones = new CheckBox { Text = Lang.T("Show limits"), AutoSize = true, Checked = true, Margin = new Padding(3, 3, 3, 3) };   // 1.18
            chkZones.CheckedChanged += (s, e) => { chart.Zones = chkZones.Checked; chart.Invalidate(); };
            new ToolTip().SetToolTip(chkZones, Lang.T("The normal range, in green. For several series with different limits: dashed lines, in each one's colour."));
            checks.Controls.Add(chkZones);
            BuildChartTools(fc);   // 1.14
            var bClear = new Button { Text = Lang.T("Clear chart"), AutoSize = true };
            bClear.Click += (s, e) => { foreach (var se in chart.Series) { se.T.Clear(); se.V.Clear(); } chart.ResetView(); };
            chartButtons.Controls.Add(bClear);
            var hint = new Label { AutoSize = true, ForeColor = Ui.Muted, MaximumSize = new Size(240, 0), Margin = new Padding(3, 8, 3, 0),
                Text = Lang.T("Wheel = zoom, mouse drag = scroll, double-click = live. Click a series in the legend = move it to the other axis.") };
            new ToolTip { AutoPopDelay = 15000 }.SetToolTip(hint, Lang.T("The series are the registers checked under “Chart” in the Read / write tab.\nHovering over the chart shows the values at that moment."));
            fc.Controls.Add(hint);
            side.Controls.Add(gChart);

            var gLog = new GroupBox { Text = Lang.T("CSV logging"), AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink, MinimumSize = new Size(262, 0), Padding = new Padding(6), Margin = new Padding(3, 10, 3, 3) };
            var fl = new FlowLayoutPanel { Location = new Point(8, 20), FlowDirection = FlowDirection.TopDown, AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink, WrapContents = false };
            gLog.Controls.Add(fl);
            fl.Controls.Add(new Label { Text = Lang.T("File:"), AutoSize = true });
            tbLogFile = new TextBox { Width = 222, ReadOnly = true };
            fl.Controls.Add(tbLogFile);
            var bPick = new Button { Text = Lang.T("Choose file…"), AutoSize = true };
            bPick.Click += (s, e) => PickLogFile();
            fl.Controls.Add(bPick);
            var fe = new FlowLayoutPanel { AutoSize = true, WrapContents = false, Margin = new Padding(0, 6, 0, 0) };
            fe.Controls.Add(new Label { Text = Lang.T("Write every"), AutoSize = true, Margin = new Padding(3, 6, 3, 0) });
            nLogEvery = new NumericUpDown { Minimum = 0, Maximum = 86400, Value = 0, Width = 60 };
            fe.Controls.Add(nLogEvery);
            fe.Controls.Add(new Label { Text = "s", AutoSize = true, Margin = new Padding(3, 6, 3, 0) });
            fl.Controls.Add(fe);
            fl.Controls.Add(new Label { Text = Lang.T("(0 = every reading cycle)"), AutoSize = true, ForeColor = Ui.Muted });
            chkComma = new CheckBox { Text = Lang.T("Decimal comma (Excel RO)"), AutoSize = true, Checked = true };
            fl.Controls.Add(chkComma);
            chkLogChartOnly = new CheckBox { Text = Lang.T("Only the registers in the chart"), AutoSize = true };
            fl.Controls.Add(chkLogChartOnly);
            btnLog = new Button { Text = Lang.T("●  Start logging"), AutoSize = true, Margin = new Padding(3, 8, 3, 3) };
            btnLog.Click += (s, e) => { if (logWriter != null) StopLogging(); else StartLogging(); };
            fl.Controls.Add(btnLog);
            lblLog = new Label { AutoSize = true, ForeColor = Ui.Muted, MaximumSize = new Size(240, 0) };
            fl.Controls.Add(lblLog);
            side.Controls.Add(gLog);

            var redraw = new System.Windows.Forms.Timer { Interval = 500 };
            redraw.Tick += (s, e) => { if (tabs.SelectedTab == page && !chart.Paused && !(chart.Smooth && chart.AtNow)) chart.Invalidate(); };
            redraw.Start();
            return page;
        }

        void SyncChartSeries()
        {
            Tag[] arr;
            lock (tagsLock) arr = tags.ToArray();
            var keep = new List<Tag>();
            foreach (var t in arr) if (t.Chart) keep.Add(t);
            // removes the series of deleted/unchecked tags
            var remove = new List<Tag>();
            foreach (var kv in seriesByTag) if (!keep.Contains(kv.Key)) remove.Add(kv.Key);
            foreach (var t in remove) seriesByTag.Remove(t);
            chart.Series.Clear();
            int i = 0;
            foreach (var t in keep)
            {
                Series s;
                if (!seriesByTag.TryGetValue(t, out s)) { s = new Series(); seriesByTag[t] = s; }
                s.Name = t.DisplayName + (t.Unit.Length > 0 && !IsEnumUnit(t.Unit) ? " [" + t.Unit + "]" : "");
                s.Color = ChartPanel.ColorFor(i++);
                s.Unit = IsEnumUnit(t.Unit) ? "" : t.Unit; s.Right = t.ChartRight; s.Owner = t; s.Bit = AreaInfo.IsBit(t.Area);
                chart.Series.Add(s);
            }
            chart.Invalidate();
        }

        void AddChartPoints(Tag[] snapshot, DateTime time)
        {
            long keepFrom = (time - ChartHistory.Keep).Ticks;
            foreach (var t in snapshot)
            {
                Series s;
                if (!t.Chart || !seriesByTag.TryGetValue(t, out s)) continue;
                s.Add(time, t.HasValue && !t.Error ? t.Value : double.NaN);
                if (s.T.Count % 500 == 0) s.TrimBefore(keepFrom);
            }
            chart.NewPoints();   // 1.17
        }

        // ---------------- logging ----------------

        void PickLogFile()
        {
            using (var d = new SaveFileDialog { Filter = "CSV (*.csv)|*.csv", FileName = "log_" + DateTime.Now.ToString("yyyyMMdd_HHmm") + ".csv", OverwritePrompt = false })
            {
                if (d.ShowDialog(this) == DialogResult.OK) tbLogFile.Text = d.FileName;
            }
        }

        void StartLogging()
        {
            if (tbLogFile.Text.Length == 0) PickLogFile();
            if (tbLogFile.Text.Length == 0) return;
            var list = new List<Tag>();
            lock (tagsLock) foreach (var t in tags) if (!chkLogChartOnly.Checked || t.Chart) list.Add(t);
            if (list.Count == 0) { lblLog.Text = Lang.T("There are no registers to log."); lblLog.ForeColor = Ui.Err; Notify(Lang.T("Logging: there are no registers to log."), Lv.Warn, false); return; }
            try
            {
                bool exists = File.Exists(tbLogFile.Text) && new FileInfo(tbLogFile.Text).Length > 0;
                logWriter = new StreamWriter(tbLogFile.Text, true, new UTF8Encoding(!exists));
                logTags = list.ToArray();
                char sep = Sep;
                var sb = new StringBuilder(Lang.T("Date") + sep + Lang.T("Time"));
                foreach (var t in logTags) sb.Append(sep).Append(Csv(t.DisplayName + (t.Unit.Length > 0 && !IsEnumUnit(t.Unit) ? " (" + t.Unit + ")" : "") + " [" + AreaInfo.Short(t.Area) + " " + t.Address + "@" + t.Slave + "]"));
                if (exists) logWriter.WriteLine();
                logWriter.WriteLine(sb.ToString());
                logWriter.Flush();
                logRows = 0; lastLog = DateTime.MinValue;
                btnLog.Text = Lang.T("■  Stop logging");
                lblLog.ForeColor = Ui.Ok;
                // A9: logging needs reading – it is started here, so the CSV does not stay empty
                bool startedReading = false;
                if (!poller.Running && Connected) { StartPolling(); startedReading = poller.Running; }
                lblLog.Text = Lang.T("Logging ") + logTags.Length + Lang.T(" registers") + (poller.Running ? "" : Lang.T(" – connect and start reading"));
                if (!poller.Running) lblLog.ForeColor = WarnColor;
                Notify(Lang.T("Logging started: ") + Ui.Count(logTags.Length, Lang.T("register"), Lang.T("registers")) + " → " + Path.GetFileName(tbLogFile.Text)
                    + (startedReading ? Lang.T(". Reading was started too, so there is something to write.") : poller.Running ? "" : Lang.T(". You are not connected: rows appear after you connect and start reading.")),
                    poller.Running ? Lv.Ok : Lv.Warn);
            }
            catch (Exception ex)
            {
                logWriter = null;
                lblLog.ForeColor = Ui.Err; lblLog.Text = Lang.T("Cannot write the file: ") + ex.Message;
                Notify(Lang.T("Logging did not start: cannot write ") + Path.GetFileName(tbLogFile.Text) + " (" + ex.Message + ")", Lv.Error);
            }
        }

        void StopLogging()
        {
            if (logWriter == null) return;
            try { logWriter.Close(); } catch { }
            logWriter = null; logTags = null;
            if (btnLog != null) btnLog.Text = Lang.T("●  Start logging");
            if (lblLog != null) { lblLog.ForeColor = Ui.Muted; lblLog.Text = Lang.T("Stopped. ") + logRows + Lang.T(" rows written."); }
            Notify(Lang.T("Logging stopped: ") + Ui.Count((int)logRows, Lang.T("row written"), Lang.T("rows written")) + ".", Lv.Info);
        }

        char Sep { get { return chkComma.Checked ? ';' : ','; } }

        static string Csv(string s)
        {
            if (s.IndexOf(';') >= 0 || s.IndexOf(',') >= 0 || s.IndexOf('"') >= 0) return "\"" + s.Replace("\"", "\"\"") + "\"";
            return s;
        }

        void LogCycle(Tag[] snapshot, DateTime time)
        {
            if (logWriter == null || logTags == null) return;
            if (nLogEvery.Value > 0 && (time - lastLog).TotalSeconds < (double)nLogEvery.Value - 0.05) return;
            lastLog = time;
            char sep = Sep;
            var sb = new StringBuilder();
            sb.Append(time.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture)).Append(sep).Append(time.ToString("HH:mm:ss.fff", CultureInfo.InvariantCulture));
            foreach (var t in logTags)
            {
                sb.Append(sep);
                if (t.HasValue && !t.Error && !double.IsNaN(t.Value))
                {
                    var v = Codec.FmtValue(t.Value, t.Type, t.Scale);
                    if (chkComma.Checked) v = v.Replace('.', ',');
                    sb.Append(v);
                }
            }
            try
            {
                logWriter.WriteLine(sb.ToString());
                logWriter.Flush();
                logRows++;
                lblLog.ForeColor = Ui.Ok;
                lblLog.Text = Lang.T("Logging ") + logTags.Length + Lang.T(" registers  •  ") + logRows + Lang.T(" rows");
            }
            catch (Exception ex)
            {
                StopLogging();
                lblLog.ForeColor = Ui.Err; lblLog.Text = Lang.T("Logging stopped: ") + ex.Message;
                Notify(Lang.T("Logging stopped because of an error: ") + ex.Message, Lv.Error);
            }
        }

        void SaveChartSettings(Dictionary<string, string> d)
        {
            d["window"] = cbWindow.SelectedIndex.ToString(CultureInfo.InvariantCulture);
            d["logfile"] = tbLogFile.Text;
            d["logevery"] = nLogEvery.Value.ToString(CultureInfo.InvariantCulture);
            d["comma"] = chkComma.Checked ? "1" : "0";
            d["logchart"] = chkLogChartOnly.Checked ? "1" : "0";
            SaveDiscoverySettings(d);
        }

        void LoadChartSettings(Dictionary<string, string> d)
        {
            string v; int i;
            if (d.TryGetValue("window", out v) && int.TryParse(v, out i) && i >= 0 && i < cbWindow.Items.Count) cbWindow.SelectedIndex = i;
            if (d.TryGetValue("logfile", out v)) tbLogFile.Text = v;
            SetNum(nLogEvery, d, "logevery");
            if (d.TryGetValue("comma", out v)) chkComma.Checked = v == "1";
            if (d.TryGetValue("logchart", out v)) chkLogChartOnly.Checked = v == "1";
            LoadDiscoverySettings(d);
        }
    }
}
