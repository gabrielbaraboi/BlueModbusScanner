using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Text;
using System.Windows.Forms;

namespace ModbusScanner
{
    // Bara de stare comună pentru toată fereastra + istoricul evenimentelor (ultimele 200).
    // Mesajele au trei niveluri: ✓ reușit (verde), ⓘ informație (albastru), ⚠ atenție (portocaliu; roșu = eroare).
    // Reușitele și informațiile trec pe gri după 6 s, dar rămân vizibile cu ora lor; avertismentele și erorile
    // rămân colorate până la mesajul următor sau până dai click pe ele.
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

        static readonly Color WarnColor = Color.FromArgb(196, 98, 0);

        static string LvIcon(Lv lv) { return lv == Lv.Ok ? "✓" : lv == Lv.Info ? "ⓘ" : "⚠"; }
        static Color LevelColor(Lv lv) { return lv == Lv.Ok ? Ui.Ok : lv == Lv.Info ? Ui.Accent : lv == Lv.Warn ? WarnColor : Ui.Err; }

        StatusStrip BuildStatusBar()
        {
            statusBar = new StatusStrip { SizingGrip = true, ShowItemToolTips = true, Font = new Font("Segoe UI", 9.5f) };
            stMsg = new ToolStripStatusLabel { Spring = true, TextAlign = ContentAlignment.MiddleLeft, ForeColor = Ui.Muted, Text = "Gata.",
                ToolTipText = "Ultimul mesaj. Click = marchează ca văzut. Toate mesajele: Istoric ▾" };
            stMsg.Click += (s, e) => { if (shown != null) stMsg.ForeColor = Ui.Muted; };
            stHistory = new ToolStripDropDownButton { Text = "Istoric", ToolTipText = "Ultimele evenimente: conectări, legătură pierdută / revenită, scrieri, importuri, exporturi, erori" };
            stHistory.DropDownOpening += (s, e) => FillHistoryMenu();
            stHistory.DropDown.Items.Add("(gol)");   // altfel săgeata nu apare până la primul eveniment
            statusBar.Items.Add(stMsg);
            statusBar.Items.Add(stHistory);
            stFade = new System.Windows.Forms.Timer { Interval = 6000 };
            stFade.Tick += (s, e) => { stFade.Stop(); stMsg.ForeColor = Ui.Muted; };
            return statusBar;
        }

        // un mesaj pentru bara de stare; remember = false pentru mesajele de moment („Se scrie…”, „3 rânduri selectate”)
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
            stMsg.ToolTipText = ev.Text + "\n\nClick = marchează ca văzut. Toate mesajele: Istoric ▾";
            stMsg.ForeColor = LevelColor(lv);
            stFade.Stop();
            if (lv == Lv.Ok || lv == Lv.Info) stFade.Start();
        }

        void FillHistoryMenu()
        {
            var dd = stHistory.DropDown;
            dd.Items.Clear();
            int n = Math.Min(15, history.Count);
            if (n == 0) dd.Items.Add(new ToolStripMenuItem("Niciun eveniment încă") { Enabled = false });
            for (int i = history.Count - 1; i >= history.Count - n; i--)
            {
                var ev = history[i];
                var txt = ev.Text.Length > 110 ? ev.Text.Substring(0, 107) + "…" : ev.Text;
                var it = new ToolStripMenuItem(ev.Time.ToString("HH:mm:ss") + "   " + LvIcon(ev.Level) + "  " + txt.Replace("&", "&&")) { ForeColor = LevelColor(ev.Level), ToolTipText = ev.Text };
                it.Click += (s, e) => ShowHistory();
                dd.Items.Add(it);
            }
            dd.Items.Add(new ToolStripSeparator());
            dd.Items.Add("Toate evenimentele (" + history.Count + ")…", null, (s, e) => ShowHistory());
            dd.Items.Add("Jurnalul scrierilor (scrieri.log)…", null, (s, e) => OpenWriteLog());
            var copy = dd.Items.Add("Copiază istoricul", null, (s, e) => CopyHistory());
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
            try { Clipboard.SetText(HistoryText()); Notify("Istoricul a fost copiat (" + history.Count + " evenimente).", Lv.Ok, false); }
            catch (Exception ex) { Notify("Nu pot copia: " + ex.Message, Lv.Error, false); }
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
            if (!File.Exists(p)) { Notify("Nicio scriere încă – jurnalul apare la prima scriere.", Lv.Info, false); return; }
            try { Process.Start(p); }
            catch
            {
                try { Process.Start("notepad.exe", "\"" + p + "\""); }
                catch (Exception ex) { Notify("Nu pot deschide " + p + ": " + ex.Message, Lv.Error); }
            }
        }

        // ---------- fereastra cu tot istoricul ----------

        class HistoryForm : Form
        {
            readonly ListView list;

            public HistoryForm(MainForm main)
            {
                Text = "Istoric – " + AboutForm.AppName;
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
                list.Columns.Add("Ora", 80);
                list.Columns.Add("", 26);
                list.Columns.Add("Eveniment", 700);
                list.KeyDown += (s, e) => { if (e.Control && e.KeyCode == Keys.C) { CopySelected(); e.Handled = true; } };
                t.Controls.Add(list, 0, 0);
                var bar = new FlowLayoutPanel { AutoSize = true, Dock = DockStyle.Fill, FlowDirection = FlowDirection.LeftToRight, WrapContents = false, Margin = new Padding(0, 6, 0, 0) };
                var bCopy = new Button { Text = "Copiază tot", AutoSize = true };
                bCopy.Click += (s, e) => main.CopyHistory();
                var bLog = new Button { Text = "Jurnalul scrierilor…", AutoSize = true };
                bLog.Click += (s, e) => main.OpenWriteLog();
                var bClear = new Button { Text = "Golește", AutoSize = true, Margin = new Padding(16, 3, 3, 3) };
                bClear.Click += (s, e) => { main.history.Clear(); list.Items.Clear(); };
                var bClose = new Button { Text = "Închide", AutoSize = true, Margin = new Padding(16, 3, 3, 3) };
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

            // cele mai noi sus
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

        // ---------- starea legăturii: „Port deschis” / „Comunică” / „niciun răspuns” ----------
        // Se calculează doar din contoarele de răspunsuri ale clientului; comunicația nu se schimbă.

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

        string OpenedText { get { return connSettings != null && connSettings.Type == Conn.Rtu ? "Port deschis" : "Conectat"; } }

        void UpdateLinkStatus()
        {
            var c = client;
            if (c == null) return;
            var now = DateTime.Now;
            long req = c.Stats.Requests, ans = c.Stats.Ok + c.Stats.Exceptions;
            if (req < linkReq || ans < linkAns) { reqAtAnswer = req; lastAnswerAt = now; }   // „Reset statistici” din Trafic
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
                Notify("Conexiunea a revenit – citirea continuă (" + connDescription + ").");
            }
            if (next != link)
            {
                var prev = link;
                link = next;
                if (next == Link.Lost) Notify(problem, Lv.Warn);
                else if (next == Link.Silent)
                    Notify(OpenedText + ", dar niciun aparat nu răspunde (" + connDescription + "). Verifică slave ID-ul, " +
                        (connSettings != null && connSettings.Type == Conn.Tcp ? "IP-ul și portul." : "baud-ul, paritatea și firele A / B."), Lv.Warn);
                else if (next == Link.Talking && prev != Link.Lost)
                    Notify(prev == Link.Silent ? "Aparatul răspunde din nou (" + connDescription + ")." : "Comunică: primul răspuns de la aparat (" + connDescription + ").");
            }
            string text; Color col;
            switch (link)
            {
                case Link.Lost: text = "⚠ " + problem; col = WarnColor; break;
                case Link.Silent: text = "● " + OpenedText + ", niciun răspuns – " + connDescription; col = WarnColor; break;
                case Link.Talking: text = "● Comunică – " + connDescription; col = Ui.Ok; break;
                default: text = "○ " + OpenedText + " – " + connDescription; col = Ui.Muted; break;
            }
            if (lblConn.Text != text) lblConn.Text = text;
            if (lblConn.ForeColor != col) lblConn.ForeColor = col;
        }

        // ---------- ID-urile care nu mai răspund / răspund din nou ----------

        readonly Dictionary<byte, bool> downIds = new Dictionary<byte, bool>();

        void UpdateDeadEvents()
        {
            if (!poller.Busy) { downIds.Clear(); return; }
            var now = poller.FailingIds();
            foreach (var id in now)
                if (!downIds.ContainsKey(id)) { downIds[id] = true; Notify("ID " + id + " nu mai răspunde (timeout de 2 ori la rând).", Lv.Warn); }
            var back = new List<byte>();
            foreach (var id in downIds.Keys) if (!now.Contains(id)) back.Add(id);
            foreach (var id in back) { downIds.Remove(id); Notify("ID " + id + " răspunde din nou."); }
        }
    }
}
