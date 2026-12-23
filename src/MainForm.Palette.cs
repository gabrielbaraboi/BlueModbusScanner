using System;
using System.Collections.Generic;
using System.Drawing;
using System.Windows.Forms;

namespace ModbusScanner
{
    // B6 (1.17): Ctrl+K – type what you want to do (“limits”, “export”, “voltage”) and press Enter.
    public partial class MainForm
    {
        class Cmd
        {
            public string Name, Words, Keys; public Action Run; public Func<string> Why;   // Why: why it is not possible now (null = possible)
            public Cmd(string name, string keys, string words, Action run, Func<string> why = null) { Name = name; Keys = keys; Words = words; Run = run; Why = why; }
        }

        List<Cmd> BuildCommands()
        {
            var l = new List<Cmd>();
            Func<string> conn = () => Connected ? null : Lang.T("connect first");
            Func<string> sel = () => SelectedTags().Count > 0 ? null : Lang.T("select a row first");
            Func<string> both = () => conn() ?? sel();
            Func<string> write = () => ReadOnlyMode ? Lang.T("“Read only” is checked") : both();
            Action<int, Action> on = null; on = (tab, a) => { tabs.SelectedIndex = tab; a(); };

            l.Add(new Cmd(Connected ? Lang.T("Disconnect") : Lang.T("Connect"), "", Lang.T("connection com port ip"), ToggleConnect));
            l.Add(new Cmd(Lang.T("Connection assistant…"), "", Lang.T("wizard start help"), ShowWizard));
            l.Add(new Cmd(Lang.T("Recent connections…"), "", Lang.T("history ip com"), ShowRecentMenu));
            l.Add(new Cmd(poller.Running ? Lang.T("Stop reading") : Lang.T("Start reading"), "F5", Lang.T("start stop cycle"), () => { if (poller.Running) StopPolling(); else StartPolling(); }, conn));
            l.Add(new Cmd(Lang.T("Read once"), "F6", "refresh", ReadOnce, conn));
            l.Add(new Cmd(Lang.T("Read the selected rows now"), "", "", ReadSelectedNow, both));
            l.Add(new Cmd(Lang.T("Reading and writing options…"), "", Lang.T("grouping retries fc16 settings"), () => on(0, ShowReadOptions)));
            l.Add(new Cmd(ReadOnlyMode ? Lang.T("Allow writing (uncheck Read only)") : Lang.T("Read only"), "", Lang.T("block writing protection lock"), () => chkReadOnly.Checked = !chkReadOnly.Checked));

            l.Add(new Cmd(Lang.T("Add registers…"), "Ctrl+N", Lang.T("new row"), () => on(0, AddTags)));
            l.Add(new Cmd(Lang.T("Delete the selected rows"), "Del", "", () => on(0, DeleteSelected), sel));
            l.Add(new Cmd(Lang.T("Duplicate for other slave IDs…"), "Ctrl+D", Lang.T("copy"), () => on(0, DuplicateSelected), sel));
            l.Add(new Cmd(Lang.T("Undo the last change"), "Ctrl+Z", Lang.T("undo back"), Undo, () => UndoText != null ? null : Lang.T("nothing to undo")));
            l.Add(new Cmd(Lang.T("Redo"), "Ctrl+Y", "redo", Redo, () => RedoText != null ? null : Lang.T("nothing to redo")));
            l.Add(new Cmd(Lang.T("Pause the selected rows"), "", Lang.T("stop reading"), () => SetPaused(true), sel));
            l.Add(new Cmd(Lang.T("Resume reading the selected rows"), "", Lang.T("paused"), () => SetPaused(false), sel));
            l.Add(new Cmd(Lang.T("Reset min / max"), "", Lang.T("minimum maximum"), () => { foreach (var t in SelectedTags()) t.ResetMinMax(); Notify(Lang.T("Min / max reset")); }, sel));
            l.Add(new Cmd(Lang.T("Limits…"), "", Lang.T("limits alarm normal range"), AskLimits, sel));
            l.Add(new Cmd(Lang.T("Bit names…"), "", Lang.T("status word bit"), EditBitNames, sel));
            l.Add(new Cmd(Lang.T("Group…"), "", Lang.T("group name"), AskGroup, sel));
            l.Add(new Cmd(Lang.T("Group by slave ID"), "", Lang.T("groups"), () => on(0, () => SetGroupMode(1))));
            l.Add(new Cmd(Lang.T("Group by group name"), "", Lang.T("groups"), () => on(0, () => SetGroupMode(2))));
            l.Add(new Cmd(Lang.T("No groups"), "", Lang.T("ungroup"), () => on(0, () => SetGroupMode(0)), () => groupMode > 0 ? null : Lang.T("the table is not grouped")));
            l.Add(new Cmd(Lang.T("Filter the table"), "Ctrl+F", Lang.T("find row"), () => { tabs.SelectedIndex = 0; tbFilter.Focus(); tbFilter.SelectAll(); }));
            l.Add(new Cmd(chkOnlyErr.Checked ? Lang.T("Show all rows") : Lang.T("Show only rows with errors"), "", Lang.T("filter"), () => on(0, () => chkOnlyErr.Checked = !chkOnlyErr.Checked)));
            l.Add(new Cmd(Lang.T("Snapshot of the current values"), "", Lang.T("compare snapshot what changed"), () => on(0, TakeSnapshot)));
            l.Add(new Cmd(Lang.T("Discard the snapshot"), "", Lang.T("compare snapshot"), DropSnapshot, () => snap != null ? null : Lang.T("there is no snapshot")));

            l.Add(new Cmd(Lang.T("Write…"), "Ctrl+Enter", Lang.T("write register value"), () => OpenWrite(SelectedTag()), write));
            l.Add(new Cmd(Lang.T("Write list with the selected rows…"), "", Lang.T("recipe parameters several devices"), () => ShowRecipe(SelectedTags())));
            l.Add(new Cmd(Lang.T("Toggle coil (ON ↔ OFF)"), "", Lang.T("relay output"), ToggleCoils, write));
            l.Add(new Cmd(Lang.T("Write log##2"), "", Lang.T("log writes"), OpenWriteLog));
            l.Add(new Cmd(Lang.T("Why doesn't it work?…"), "", Lang.T("error timeout diagnosis problem"), () => ShowWhy(null)));
            l.Add(new Cmd(Lang.T("Find the type from the value…"), "", Lang.T("float byte order"), ShowTypeFinder, sel));
            l.Add(new Cmd(Lang.T("Identify the device (FC43)…"), "", Lang.T("vendor model version"), IdentifySelected, both));
            l.Add(new Cmd(Lang.T("Line test…"), "", Lang.T("quality rs485 crc errors"), ShowLineTest));
            l.Add(new Cmd(Lang.T("Link diagram…"), "", Lang.T("gateway network topology where it breaks diagnosis"), ShowLinkMap));
            l.Add(new Cmd(Lang.T("Device library…"), "", Lang.T("template vendor meter download github"), ShowDeviceLibrary));
            l.Add(new Cmd(Lang.T("Line summary (Terminal)…"), "", Lang.T("listen sniffer master rs485 who answers"), ShowBusWatch));
            l.Add(new Cmd(Lang.T("Statistics by slave ID…"), "", Lang.T("timeout percent response"), ShowSlaveStats));
            l.Add(new Cmd(Lang.T("Event history"), "", Lang.T("messages errors"), ShowHistory));

            l.Add(new Cmd(Lang.T("Open a list…"), "Ctrl+O", Lang.T("template file"), () => { tabs.SelectedIndex = 0; ShowOpenMenu(btnOpenList); }));
            l.Add(new Cmd(Lang.T("Save list"), "Ctrl+S", Lang.T("template file"), () => SaveCurrent()));
            l.Add(new Cmd(Lang.T("Save as a new template…"), "Ctrl+Shift+S", Lang.T("list file"), () => SaveTemplate()));
            l.Add(new Cmd(Lang.T("Paste registers from Excel"), "Ctrl+V", Lang.T("import table"), () => on(0, PasteFromClipboard)));
            l.Add(new Cmd(Lang.T("Import from CSV / TXT file…"), "", Lang.T("excel table"), ImportFileDialog));
            l.Add(new Cmd(Lang.T("Export the register map for SCADA…"), "", "excel xlsx", ExportHarta));
            l.Add(new Cmd(Lang.T("Export the table with the values read…"), "", Lang.T("excel xlsx report"), ExportValues));
            l.Add(new Cmd(Lang.T("Copy the whole table"), "", "excel clipboard", CopyAllTags));

            l.Add(new Cmd(Lang.T("Add the selected rows to the chart"), "", "trend", () => SetChartSelected(true), sel));
            l.Add(new Cmd(Lang.T("Save the chart as an image…"), "", Lang.T("png picture"), () => on(1, SaveChartImage)));
            l.Add(new Cmd(Lang.T("Copy the chart as an image"), "", Lang.T("png picture clipboard"), () => on(1, CopyChartImage)));
            l.Add(new Cmd(chkZones.Checked ? Lang.T("Hide limits on the chart") : Lang.T("Show limits on the chart"), "", Lang.T("normal range limits"), () => on(1, () => chkZones.Checked = !chkZones.Checked)));
            l.Add(new Cmd(Lang.T("Axes by unit on the chart"), "", Lang.T("second axis"), () => on(1, AxesByUnit)));
            l.Add(new Cmd(logWriter == null ? Lang.T("Start CSV logging") : Lang.T("Stop CSV logging"), "", Lang.T("record file"), () => { tabs.SelectedIndex = 1; if (logWriter == null) StartLogging(); else StopLogging(); }));
            l.Add(new Cmd(Lang.T("Large display (selected rows)"), "F11", Lang.T("screen digits gauges"), ShowBigDisplay, sel));

            l.Add(new Cmd(detailOn ? Lang.T("Hide the details panel") : Lang.T("Show the details panel"), "Ctrl+I", Lang.T("right side"), () => on(0, () => SetDetail(!detailOn))));
            for (int i = 0; i < 3; i++) { int d = i; if (d != density) l.Add(new Cmd(DensityNames[i], "", Lang.T("appearance density height"), () => SetDensity(d))); }
            l.Add(new Cmd(animUser ? Lang.T("Turn animations off") : Lang.T("Turn animations on"), "", Lang.T("appearance motion"), () => SetAnimations(!animUser)));
            l.Add(new Cmd(Lang.T("Choose the table columns…"), "", Lang.T("show hide column"), () => { tabs.SelectedIndex = 0; headerMenu.Show(grid, new Point(Theme.S(40), Theme.S(30))); }));
            for (int c = 0; c < grid.Columns.Count; c++)
            {
                if (c == ColName || c == ColValue || c == ColDiff) continue;
                int col = c; var title = c == ColChart ? Lang.T("Chart") : grid.Columns[c].HeaderText;
                l.Add(new Cmd((grid.Columns[c].Visible ? Lang.T("Hide column ") : Lang.T("Show column ")) + title, "", "", () => on(0, () => SetColumnVisible(col, !grid.Columns[col].Visible))));
            }
            for (int i = 0; i < NavNames.Length; i++) { int x = i; l.Add(new Cmd(Lang.T("Go to ") + NavNames[i], "", "tab " + NavGroupNames[NavGroupOf(i)], () => tabs.SelectedIndex = x)); }
            l.Add(new Cmd(Lang.T("The manual, at the open section"), "F1", Lang.T("help pdf"), () => ShowManual(tabs.SelectedIndex)));
            l.Add(new Cmd("Language / Limba: " + (Lang.Code == "ro" ? "English" : "Română"), "", "language limba english romana romanian", () => { Lang.Chosen = Lang.Code == "ro" ? "en" : "ro"; RestartApp(); }));
            l.Add(new Cmd(Lang.T("Check for updates…"), "", Lang.T("new version update install"), CheckUpdateFromMenu));
            l.Add(new Cmd(Lang.T("About the application"), "", Lang.T("version"), ShowAbout));

            // the registers in the list too
            Tag[] arr; lock (tagsLock) arr = tags.ToArray();
            foreach (var t in arr) { var x = t; l.Add(new Cmd(t.DisplayName, "ID " + t.Slave + " · " + AreaInfo.Short(t.Area) + " " + t.Address, Lang.T("register ") + Ui.Modicon(t.Area, t.Address) + " " + t.Group, () => { if (FilterActive) { tbFilter.Text = ""; chkOnlyErr.Checked = false; snapOnlyChanged = false; ApplyFilter(); } SelectRow(x); grid.Focus(); })); }
            return l;
        }

        // all words must appear; matches in the name, at the start of a word, come first
        internal static int MatchScore(string name, string words, string query)
        {
            var n = " " + Norm(name); var all = n + " " + Norm(words); int score = 0;
            foreach (var q in Norm(query).Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries))
            {
                if (all.IndexOf(q, StringComparison.Ordinal) < 0) return -1;
                score += n.StartsWith(" " + q, StringComparison.Ordinal) ? 100 : n.IndexOf(" " + q, StringComparison.Ordinal) >= 0 ? 60 : n.IndexOf(q, StringComparison.Ordinal) >= 0 ? 30 : 10;
            }
            return score;
        }

        PaletteForm palette;

        void ShowPalette()
        {
            if (palette != null && !palette.IsDisposed) { palette.CloseBack(); return; }
            palette = new PaletteForm(this, BuildCommands());
            palette.Show(this);
        }

        class PaletteForm : AppForm
        {
            readonly MainForm main; readonly List<Cmd> all; readonly TextBox tb; readonly ListBox lb; bool closing;

            public PaletteForm(MainForm m, List<Cmd> cmds)
            {
                main = m; all = cmds;
                Text = Lang.T("Find a command or a register"); FormBorderStyle = FormBorderStyle.FixedToolWindow; ShowInTaskbar = false; KeyPreview = true;
                StartPosition = FormStartPosition.Manual; Font = new Font("Segoe UI", 10f); ClientSize = new Size(560, 380); BackColor = Theme.Work;
                tb = new TextBox { Dock = DockStyle.Top, Font = new Font("Segoe UI", 13f), BorderStyle = BorderStyle.FixedSingle };
                lb = new ListBox { Dock = DockStyle.Fill, BorderStyle = BorderStyle.None, DrawMode = DrawMode.OwnerDrawFixed, IntegralHeight = false, ItemHeight = TextRenderer.MeasureText("Ag", Font).Height + Theme.S(8) };
                Controls.Add(lb); Controls.Add(tb);
                tb.TextChanged += (s, e) => Fill();
                lb.DrawItem += DrawRow;
                lb.MouseClick += (s, e) => { if (lb.IndexFromPoint(e.Location) >= 0) Run(); };
                KeyDown += (s, e) =>
                {
                    int n = lb.Items.Count, i = lb.SelectedIndex;
                    if (e.KeyCode == Keys.Escape || e.KeyData == (Keys.Control | Keys.K)) CloseBack();
                    else if (e.KeyCode == Keys.Enter) Run();
                    else if (e.KeyCode == Keys.Down && n > 0) lb.SelectedIndex = (i + 1) % n;
                    else if (e.KeyCode == Keys.Up && n > 0) lb.SelectedIndex = (i + n - 1) % n;
                    else if (e.KeyCode == Keys.PageDown && n > 0) lb.SelectedIndex = Math.Min(n - 1, i + 8);
                    else if (e.KeyCode == Keys.PageUp && n > 0) lb.SelectedIndex = Math.Max(0, i - 8);
                    else return;
                    e.Handled = e.SuppressKeyPress = true;
                };
                Load += (s, e) => { var b = main.Bounds; Location = new Point(b.Left + (b.Width - Width) / 2, b.Top + Theme.S(90)); };
                Shown += (s, e) => tb.Focus();
                Deactivate += (s, e) => { if (!closing) CloseLater(false); };   // as in ⚙ Reading: first the focus moves, then it closes
                Fill();
            }

            internal string Query { get { return tb.Text; } set { tb.Text = value; } }
            internal List<string> Shown_ { get { var l = new List<string>(); foreach (Cmd c in lb.Items) l.Add(c.Name); return l; } }

            void Fill()
            {
                var hits = new List<KeyValuePair<int, Cmd>>(); int k = 0;
                foreach (var c in all) { int s = MatchScore(c.Name, c.Words, tb.Text); if (s >= 0) hits.Add(new KeyValuePair<int, Cmd>(s * 10000 - k++, c)); }
                hits.Sort((a, b) => b.Key.CompareTo(a.Key));
                lb.BeginUpdate(); lb.Items.Clear();
                for (int i = 0; i < hits.Count && i < 200; i++) lb.Items.Add(hits[i].Value);
                if (lb.Items.Count > 0) lb.SelectedIndex = 0;
                lb.EndUpdate();
            }

            void DrawRow(object s, DrawItemEventArgs e)
            {
                if (e.Index < 0 || e.Index >= lb.Items.Count) return;
                var c = (Cmd)lb.Items[e.Index]; bool sel = (e.State & DrawItemState.Selected) != 0; var why = c.Why != null ? c.Why() : null;
                using (var b = new SolidBrush(sel ? Theme.SelBack : Theme.Work)) e.Graphics.FillRectangle(b, e.Bounds);
                var right = why ?? c.Keys; int rw = right.Length > 0 ? TextRenderer.MeasureText(right, lb.Font).Width : 0;
                var fl = TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix | TextFormatFlags.SingleLine | TextFormatFlags.EndEllipsis;
                TextRenderer.DrawText(e.Graphics, c.Name, lb.Font, new Rectangle(e.Bounds.Left + Theme.S(8), e.Bounds.Top, e.Bounds.Width - rw - Theme.S(24), e.Bounds.Height), why != null ? Theme.PausedText : Theme.Text, fl);
                TextRenderer.DrawText(e.Graphics, right, lb.Font, new Rectangle(e.Bounds.Right - rw - Theme.S(8), e.Bounds.Top, rw + Theme.S(4), e.Bounds.Height), Theme.Muted, fl);
            }

            internal void Run()
            {
                var c = lb.SelectedItem as Cmd; if (c == null) return;
                var why = c.Why != null ? c.Why() : null;
                if (why != null) { main.Notify(c.Name.TrimEnd('…') + ": " + why + ".", Lv.Info, false); return; }
                CloseBack();
                main.BeginInvoke((Action)(() => c.Run()));
            }

            internal void CloseBack() { if (closing) return; main.Activate(); CloseLater(true); }

            void CloseLater(bool force)
            {
                closing = true;
                if (!main.IsHandleCreated) return;
                main.BeginInvoke((Action)(() => { if (!IsDisposed) { Close(); Dispose(); } }));
            }
        }
    }
}
