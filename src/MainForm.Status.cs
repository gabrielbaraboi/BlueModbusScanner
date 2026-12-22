using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Text;
using System.Windows.Forms;

namespace ModbusScanner
{
    // Status bar shared by the whole window + event history (the last 200).
    // Messages have three levels: ✓ success (green), ⓘ information (blue), ⚠ attention (orange; red = error).
    // Successes and information turn grey after 6 s but stay visible with their time; warnings and errors
    // stay coloured until the next message or until you click them.
    public partial class MainForm
    {
        public enum Lv { Ok, Info, Warn, Error }

        class Event { public DateTime Time; public Lv Level; public string Text; }

        readonly List<Event> history = new List<Event>();
        const int HistoryMax = 200;
        StatusStrip statusBar;
        ToolStripStatusLabel stMsg;
        ToolStripDropDownButton stHistory;
        System.Windows.Forms.Timer stFade;
        Event shown;
        HistoryForm historyForm;

        static Color WarnColor { get { return Ui.Warn; } }

        static string LvIcon(Lv lv) { return lv == Lv.Ok ? "✓" : lv == Lv.Info ? "ⓘ" : "⚠"; }
        static Color LevelColor(Lv lv) { return lv == Lv.Ok ? Ui.Ok : lv == Lv.Info ? Ui.Accent : lv == Lv.Warn ? WarnColor : Ui.Err; }

        StatusStrip BuildStatusBar()
        {
            statusBar = new StatusStrip { SizingGrip = true, ShowItemToolTips = true, Font = new Font("Segoe UI", 9.5f) };
            stMsg = new ToolStripStatusLabel { Spring = true, TextAlign = ContentAlignment.MiddleLeft, ForeColor = Ui.Muted, Text = Lang.T("Done."),
                ToolTipText = Lang.T("The last message. Click = mark as seen. All messages: History ▾") };
            stMsg.Click += (s, e) => { if (shown != null) stMsg.ForeColor = Ui.Muted; };
            stHistory = new ToolStripDropDownButton { Text = Lang.T("History"), ToolTipText = Lang.T("Recent events: connections, link lost / restored, writes, imports, exports, errors") };
            stHistory.DropDownOpening += (s, e) => FillHistoryMenu();
            stHistory.DropDown.Items.Add(Lang.T("(empty)##2"));   // otherwise the arrow does not appear until the first event
            statusBar.Items.Add(stMsg);
            statusBar.Items.Add(stHistory);
            stFade = new System.Windows.Forms.Timer { Interval = 6000 };
            stFade.Tick += (s, e) => { stFade.Stop(); stMsg.ForeColor = Ui.Muted; };
            return statusBar;
        }

        // a message for the status bar; remember = false for momentary messages (“Writing…”, “3 rows selected”)
        void Notify(string msg, Lv lv = Lv.Ok, bool remember = true)
        {
            if (string.IsNullOrEmpty(msg) || stMsg == null) return;
            if (InvokeRequired)
            {
                try { BeginInvoke((Action)(() => Notify(msg, lv, remember))); } catch { }
                return;
            }
            var ev = new Event { Time = DateTime.Now, Level = lv, Text = msg.Trim() };
            if (remember)
            {
                history.Add(ev);
                if (history.Count > HistoryMax) history.RemoveAt(0);
                if (historyForm != null && !historyForm.IsDisposed) historyForm.Add(ev, true);
            }
            shown = ev;
            stMsg.Text = ev.Time.ToString("HH:mm:ss") + "   " + LvIcon(lv) + " " + ev.Text.Replace("&", "&&");
            stMsg.ToolTipText = ev.Text + Lang.T("\n\nClick = mark as seen. All messages: History ▾");
            stMsg.ForeColor = LevelColor(lv);
            stFade.Stop();
            if (lv == Lv.Ok || lv == Lv.Info) stFade.Start();
        }

        void FillHistoryMenu()
        {
            var dd = stHistory.DropDown;
            dd.Items.Clear();
            int n = Math.Min(15, history.Count);
            if (n == 0) dd.Items.Add(new ToolStripMenuItem(Lang.T("No events yet")) { Enabled = false });
            for (int i = history.Count - 1; i >= history.Count - n; i--)
            {
                var ev = history[i];
                var txt = ev.Text.Length > 110 ? ev.Text.Substring(0, 107) + "…" : ev.Text;
                var it = new ToolStripMenuItem(ev.Time.ToString("HH:mm:ss") + "   " + LvIcon(ev.Level) + "  " + txt.Replace("&", "&&")) { ForeColor = LevelColor(ev.Level), ToolTipText = ev.Text };
                it.Click += (s, e) => ShowHistory();
                dd.Items.Add(it);
            }
            dd.Items.Add(new ToolStripSeparator());
            dd.Items.Add(Lang.T("All events (") + history.Count + ")…", null, (s, e) => ShowHistory());
            dd.Items.Add(Lang.T("Write log (scrieri.log)…"), null, (s, e) => OpenWriteLog());
            var copy = dd.Items.Add(Lang.T("Copy history"), null, (s, e) => CopyHistory());
            copy.Enabled = history.Count > 0;
        }

        string HistoryText()
        {
            var sb = new StringBuilder();
            foreach (var ev in history) sb.Append(ev.Time.ToString("yyyy-MM-dd HH:mm:ss")).Append("  ").Append(LvIcon(ev.Level)).Append("  ").Append(ev.Text).Append("\r\n");
            return sb.ToString();
        }

        void CopyHistory()
        {
            if (history.Count == 0) return;
            try { Clipboard.SetText(HistoryText()); Notify(Lang.T("History was copied (") + history.Count + Lang.T(" events)."), Lv.Ok, false); }
            catch (Exception ex) { Notify(Lang.T("Cannot copy: ") + ex.Message, Lv.Error, false); }
        }

        void ShowHistory()
        {
            if (historyForm == null || historyForm.IsDisposed)
            {
                historyForm = new HistoryForm(this);
                foreach (var ev in history) historyForm.Add(ev, false);
                historyForm.Show(this);
            }
            else { if (historyForm.WindowState == FormWindowState.Minimized) historyForm.WindowState = FormWindowState.Normal; historyForm.Activate(); }
        }

        void OpenWriteLog()
        {
            var p = WriteLog.FilePath;
            if (!File.Exists(p)) { Notify(Lang.T("No write yet – the log appears after the first write."), Lv.Info, false); return; }
            try { Process.Start(p); }
            catch
            {
                try { Process.Start("notepad.exe", "\"" + p + "\""); }
                catch (Exception ex) { Notify(Lang.T("Cannot open ") + p + ": " + ex.Message, Lv.Error); }
            }
        }

        // ---------- the window with the whole history ----------

        class HistoryForm : AppForm
        {
            readonly ListView list;

            public HistoryForm(MainForm main)
            {
                Text = Lang.T("History – ") + AboutForm.AppName;
                Font = new Font("Segoe UI", 9.5f);
                AutoScaleMode = AutoScaleMode.Dpi;
                StartPosition = FormStartPosition.CenterParent;
                ShowInTaskbar = false;
                MinimizeBox = false;
                Size = new Size(860, 460);
                MinimumSize = new Size(480, 240);
                var t = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 2, Padding = new Padding(8) };
                t.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
                t.RowStyles.Add(new RowStyle(SizeType.AutoSize));
                list = new ListView { Dock = DockStyle.Fill, View = View.Details, FullRowSelect = true, HeaderStyle = ColumnHeaderStyle.Nonclickable, HideSelection = false, ShowItemToolTips = true };
                list.Columns.Add(Lang.T("Time"), 80);
                list.Columns.Add("", 26);
                list.Columns.Add(Lang.T("Event"), 700);
                list.KeyDown += (s, e) => { if (e.Control && e.KeyCode == Keys.C) { CopySelected(); e.Handled = true; } };
                t.Controls.Add(list, 0, 0);
                var bar = new FlowLayoutPanel { AutoSize = true, Dock = DockStyle.Fill, FlowDirection = FlowDirection.LeftToRight, WrapContents = false, Margin = new Padding(0, 6, 0, 0) };
                var bCopy = new Button { Text = Lang.T("Copy all"), AutoSize = true };
                bCopy.Click += (s, e) => main.CopyHistory();
                var bLog = new Button { Text = Lang.T("Write log…"), AutoSize = true };
                bLog.Click += (s, e) => main.OpenWriteLog();
                var bClear = new Button { Text = Lang.T("Clear"), AutoSize = true, Margin = new Padding(16, 3, 3, 3) };
                bClear.Click += (s, e) => { main.history.Clear(); list.Items.Clear(); };
                var bClose = new Button { Text = Lang.T("Close"), AutoSize = true, Margin = new Padding(16, 3, 3, 3) };
                bClose.Click += (s, e) => Close();
                CancelButton = bClose;
                bar.Controls.Add(bCopy); bar.Controls.Add(bLog); bar.Controls.Add(bClear); bar.Controls.Add(bClose);
                t.Controls.Add(bar, 0, 1);
                Controls.Add(t);
                Resize += (s, e) => FitColumn();
                Load += (s, e) => FitColumn();
            }

            void FitColumn()
            {
                int w = list.ClientSize.Width - list.Columns[0].Width - list.Columns[1].Width - 4;
                if (w > 100) list.Columns[2].Width = w;
            }

            // newest on top
            public void Add(Event ev, bool newest)
            {
                var it = new ListViewItem(new[] { ev.Time.ToString("HH:mm:ss"), LvIcon(ev.Level), ev.Text }) { ForeColor = LevelColor(ev.Level), ToolTipText = ev.Time.ToString("dd.MM.yyyy HH:mm:ss") + "  " + ev.Text };
                list.Items.Insert(0, it);
                while (list.Items.Count > HistoryMax) list.Items.RemoveAt(list.Items.Count - 1);
            }

            void CopySelected()
            {
                var sb = new StringBuilder();
                for (int i = list.SelectedItems.Count - 1; i >= 0; i--)
                {
                    var it = list.SelectedItems[i];
                    sb.Append(it.SubItems[0].Text).Append("  ").Append(it.SubItems[1].Text).Append("  ").Append(it.SubItems[2].Text).Append("\r\n");
                }
                if (sb.Length > 0) try { Clipboard.SetText(sb.ToString()); } catch { }
            }
        }

        // ---------- link state: “Port open” / “Communicating” / “no response” ----------
        // Computed only from the client's response counters; the communication does not change.

        enum Link { None, Opened, Talking, Silent, Lost }
        Link link = Link.None;
        long linkReq, linkAns, reqAtAnswer;
        DateTime lastAnswerAt;
        bool everAnswered;
        ConnSettings connSettings;

        void ResetLinkTracking()
        {
            link = Link.None; linkReq = 0; linkAns = 0; reqAtAnswer = 0; everAnswered = false; lastAnswerAt = DateTime.Now;
        }

        string OpenedText { get { return connSettings != null && connSettings.Type == Conn.Rtu ? Lang.T("Port open") : Lang.T("Connected"); } }

        void UpdateLinkStatus()
        {
            var c = client;
            if (c == null) return;
            var now = DateTime.Now;
            long req = c.Stats.Requests, ans = c.Stats.Ok + c.Stats.Exceptions;
            if (req < linkReq || ans < linkAns) { reqAtAnswer = req; lastAnswerAt = now; }   // “Reset statistics” in Traffic
            if (ans > linkAns) { reqAtAnswer = req; lastAnswerAt = now; everAnswered = true; }
            linkReq = req; linkAns = ans;

            var problem = c.T.LinkProblem;
            int quiet = Math.Max(3000, 2 * (int)nTimeout.Value + 500);
            Link next;
            if (problem != null) next = Link.Lost;
            else if (req - reqAtAnswer >= 2 && (now - lastAnswerAt).TotalMilliseconds > quiet) next = Link.Silent;
            else if (everAnswered) next = Link.Talking;
            else next = Link.Opened;

            if (c.T.Restored)
            {
                c.T.Restored = false;
                Notify(Lang.T("The connection is back – reading continues (") + connDescription + ").");
            }
            if (next != link)
            {
                var prev = link;
                link = next;
                if (next == Link.Lost) Notify(problem, Lv.Warn);
                else if (next == Link.Silent)
                    Notify(OpenedText + Lang.T(", but no device responds (") + connDescription + Lang.T("). Check the slave ID, ") +
                        (connSettings != null && connSettings.Type == Conn.Tcp ? Lang.T("the IP and the port.") : Lang.T("the baud rate, the parity and the A / B wires.")), Lv.Warn);
                else if (next == Link.Talking && prev != Link.Lost)
                    Notify(prev == Link.Silent ? Lang.T("The device responds again (") + connDescription + ")." : Lang.T("Communicating: first response from the device (") + connDescription + ").");
            }
            string text; Color col;
            switch (link)
            {
                case Link.Lost: text = "⚠ " + problem; col = WarnColor; break;
                case Link.Silent: text = "● " + OpenedText + Lang.T(", no response – ") + connDescription; col = WarnColor; break;
                case Link.Talking: text = Lang.T("● Communicating – ") + connDescription; col = Ui.Ok; break;
                default: text = "○ " + OpenedText + " – " + connDescription; col = Ui.Muted; break;
            }
            if (lblConn.Text != text) lblConn.Text = text;
            if (lblConn.ForeColor != col) lblConn.ForeColor = col;
        }

        // ---------- IDs that no longer respond / respond again ----------

        readonly Dictionary<byte, bool> downIds = new Dictionary<byte, bool>();

        void UpdateDeadEvents()
        {
            if (!poller.Busy) { downIds.Clear(); return; }
            var now = poller.FailingIds();
            foreach (var id in now)
                if (!downIds.ContainsKey(id)) { downIds[id] = true; Notify("ID " + id + Lang.T(" no longer responds (timed out twice in a row)."), Lv.Warn); }
            var back = new List<byte>();
            foreach (var id in downIds.Keys) if (!now.Contains(id)) back.Add(id);
            foreach (var id in back) { downIds.Remove(id); Notify("ID " + id + Lang.T(" responds again.")); }
        }
    }
}
