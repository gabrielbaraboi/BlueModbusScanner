using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Globalization;
using System.Windows.Forms;

namespace ModbusScanner
{
    // Bara de navigare (C2, refăcută în 1.9.3 – 1.9.4):
    //  - grupuri în casete cu chenar: LUCRU · CĂUTARE · DIAGNOZĂ · SIMULARE, iar UNELTE (Parser, HEX) în dreapta;
    //  - grupul tab-ului deschis are chenar albastru, mai gros;
    //  - fiecare tab are pictogramă și un semn de activitate (Terminal conectat, Slave pornit, logare, căutare, erori);
    //  - în dreapta: starea conexiunii principale (click = Citire / scriere) și „?” (Despre);
    //  - orice tab în afară de Citire / scriere se poate muta într-o fereastră separată (click dreapta pe tab).
    public partial class MainForm
    {
        Control nav;                    // tot rândul de navigare
        WrapFlow navLeft;               // grupurile din stânga (trec pe rândul următor la fereastră îngustă)
        FlowLayoutPanel navRight;       // UNELTE, starea conexiunii, „?”
        readonly List<RadioButton> navButtons = new List<RadioButton>();
        readonly List<FlowLayoutPanel> navBoxes = new List<FlowLayoutPanel>();
        readonly List<Label> navGroupLabels = new List<Label>();
        NavPill lblNavStatus;
        Button btnNavHelp;
        ToolTip navTip;
        int navActiveGroup = -1;
        bool navSync;

        static readonly string[] NavGroupNames = { "Lucru", "Căutare", "Diagnoză", "Simulare", "Unelte" };
        static readonly string[] NavGroupTips =
        {
            "Ce folosești zilnic: citești, scrii, urmărești pe grafic și loghezi.",
            "Când nu știi încă setările sau adresele: găsește dispozitivele de pe linie și registrele care răspund.",
            "Când ceva nu merge pe fir: cadrele trimise și primite, terminal cu octeți bruți.",
            "Programul se dă drept echipament Modbus (slave): testezi un SCADA, un HMI sau un PLC fără aparatul real.",
            "Calculatoare care nu comunică: decodor de cadre Modbus și convertor HEX ↔ valori."
        };
        static readonly int[][] NavGroupTabs = { new[] { 0, 1 }, new[] { 2, 3 }, new[] { 4, 5 }, new[] { 6 }, new[] { 7, 8 } };
        const int NavToolsGroup = 4;    // grupul pus în dreapta
        static readonly string[] NavNames = { "Citire / scriere", "Grafic și logare", "Dispozitive", "Registre", "Trafic", "Terminal", "Slave", "Parser", "HEX" };
        // pictograme (Segoe MDL2 Assets / Segoe Fluent Icons): listă, grafic, dispozitive, grilă, săgeți, consolă, robot, cod, calculator
        static readonly char[] NavGlyphs = { '\uE8FD', '\uE9D2', '\uE772', '\uE71D', '\uE8AB', '\uE756', '\uE99A', '\uE943', '\uE8EF' };
        // loc rezervat pentru semnul de activitate: număr de erori, procent de căutare, punct
        static readonly int[] NavBadgeRoom = { 26, 16, 34, 34, 16, 16, 22, 16, 16 };

        static readonly Color NavSelBack = Theme.BrandCyan;                  // tab ales: cyan BlueNote, text negru
        static Color NavGroupBack { get { return Theme.Dark ? Color.FromArgb(44, 51, 62) : Color.FromArgb(244, 244, 244); } }   // celula cu numele grupului
        static Color NavGroupText { get { return Theme.Dark ? Color.FromArgb(170, 196, 230) : Color.FromArgb(26, 26, 26); } }
        static readonly Color NavGroupActiveBack = Theme.BrandBlack;        // grupul activ: negru, text alb
        static Color NavLine { get { return Theme.Dark ? Color.FromArgb(78, 88, 104) : Color.FromArgb(190, 190, 190); } }   // chenarul grupului
        static readonly Color BadgeRed = Theme.BrandRed;
        static Color BadgeLimit { get { return LimitColor; } }   // 1.13: valori în afara pragurilor. Proprietate, nu câmp: LimitColor e în alt fișier și se inițializa după, deci semnul ieșea transparent
        static readonly Color BadgeGreen = Theme.BrandGreen;
        static readonly Color BadgeAmber = Theme.BrandCyan;   // căutare în curs

        Control WrapTabsWithNav()
        {
            var body = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 2, Margin = new Padding(0) };
            body.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            body.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            body.RowStyles.Add(new RowStyle(SizeType.Percent, 100));

            var row = new TableLayoutPanel { Dock = DockStyle.Fill, AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink, ColumnCount = 2, RowCount = 1, Margin = new Padding(0, 2, 0, 4) };
            row.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            row.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
            row.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            navLeft = new WrapFlow { Dock = DockStyle.Fill, Margin = new Padding(0) };
            navRight = new FlowLayoutPanel { AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink, WrapContents = false, Margin = new Padding(0), Anchor = AnchorStyles.Top | AnchorStyles.Right };
            row.Controls.Add(navLeft, 0, 0);
            row.Controls.Add(navRight, 1, 0);
            nav = row;

            navTip = new ToolTip { AutoPopDelay = 12000 };
            int h = TextRenderer.MeasureText("Ag", Font).Height + Theme.S(10);
            for (int g = 0; g < NavGroupNames.Length; g++)
                (g == NavToolsGroup ? (Control)navRight : navLeft).Controls.Add(BuildNavGroup(g, h));

            // starea conexiunii principale: se vede pe orice tab, și pe Terminal / Slave, unde sus e bara lor
            lblNavStatus = new NavPill { Height = h + 4, Width = 160, Margin = new Padding(0, 2, 4, 2), ForeColor = Ui.Muted, Text = "○ Neconectat" };
            lblNavStatus.Click += (s, e) => tabs.SelectedIndex = 0;
            navTip.SetToolTip(lblNavStatus, "Conexiunea principală (cea de la Citire / scriere). Click: mergi la Citire / scriere.");
            navRight.Controls.Add(lblNavStatus);
            leds = new TxRxLeds { Size = new Size(Theme.S(22), h + 4), Margin = new Padding(0, 2, 4, 2) };   // 1.17
            navTip.SetToolTip(leds, "TX = cerere trimisă, RX = răspuns primit, pe conexiunea principală.\nRX roșu = răspuns stricat (CRC greșit sau incomplet). TX fără RX = nu răspunde nimeni.");
            navRight.Controls.Add(leds);

            // „?” = Despre (înainte era un buton mare în bara de sus)
            btnNavHelp = new Button
            {
                Text = "?", Size = new Size(h + 4, h + 4), Margin = new Padding(0, 2, 0, 2), FlatStyle = FlatStyle.Flat,
                Font = new Font(Font, FontStyle.Bold), Cursor = Cursors.Hand, UseVisualStyleBackColor = false
            };
            btnNavHelp.Click += (s, e) => ShowAbout();
            navTip.SetToolTip(btnNavHelp, "Despre: versiunea, autorul, manualul. F1 = manualul, la secțiunea tab-ului deschis. Ctrl+K = caută orice comandă");
            navRight.Controls.Add(btnNavHelp);
            Theme.Skip(nav); Theme.NoScale(nav);   // navigarea își ia singură culorile și mărimile
            ApplyNavTheme();

            // antetul TabControl-ului devine 1 pixel: navigarea de mai sus îl înlocuiește
            tabs.Appearance = TabAppearance.FlatButtons;
            tabs.SizeMode = TabSizeMode.Fixed;
            tabs.ItemSize = new Size(0, 1);
            tabs.SelectedIndexChanged += (s, e) => SyncNav();
            // tab-ul salvat se alege înainte ca fereastra să existe, când TabControl nu anunță schimbarea:
            // la afișare, navigarea și bara de sus se potrivesc cu tab-ul deschis
            Shown += (s, e) => { SyncNav(); UpdateConnBarMode(); RestoreDetached(); };
            body.Controls.Add(nav, 0, 0);
            body.Controls.Add(tabs, 0, 1);
            SyncNav();
            return body;
        }

        FlowLayoutPanel BuildNavGroup(int g, int h)
        {
            var box = new FlowLayoutPanel
            {
                AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink, WrapContents = false, Padding = new Padding(2),
                Margin = new Padding(0, 2, g == NavToolsGroup ? 8 : 10, 2), BackColor = Theme.Work, Tag = g
            };
            var groupFont = new Font(Font.FontFamily, 7.5f, FontStyle.Bold);
            var name = NavGroupNames[g].ToUpperInvariant();
            var gl = new Label
            {
                Text = name, AutoSize = false, TextAlign = ContentAlignment.MiddleCenter, Font = groupFont,
                ForeColor = NavGroupText, BackColor = NavGroupBack, Margin = new Padding(0, 0, 1, 0),
                Size = new Size(TextRenderer.MeasureText(name, groupFont).Width + Theme.S(14), h)
            };
            navTip.SetToolTip(gl, NavGroupTips[g]);
            box.Controls.Add(gl);
            navGroupLabels.Add(gl);
            var bold = new Font(Font, FontStyle.Bold);
            foreach (int idx in NavGroupTabs[g])
            {
                if (idx >= tabs.TabPages.Count) continue;
                var b = new NavButton { Text = NavNames[idx], Tag = idx, Glyph = NavGlyphs[idx], BadgeRoom = NavBadgeRoom[idx] };
                // lățimea se socotește pe textul îngroșat și cu loc pentru semn: nimic nu se mută când se schimbă ceva
                b.Size = new Size(b.MeasureWidth(bold), h);
                b.CheckedChanged += (s, e) =>
                {
                    var rb = (NavButton)s;
                    if (!rb.Checked || navSync) return;
                    int i = (int)rb.Tag;
                    tabs.SelectedIndex = i;
                    Form f;
                    if (detachedForms.TryGetValue(i, out f)) BeginInvoke((Action)(() => ShowDetached(i)));
                };
                b.MouseUp += (s, e) => { if (e.Button == MouseButtons.Right) ShowNavMenu((NavButton)s, e.Location); };
                navTip.SetToolTip(b, NavTipText(idx, null));
                navButtons.Add(b);
                box.Controls.Add(b);
            }
            // chenarul grupului (albastru și dublu la grupul tab-ului deschis) și linia dintre nume și tab-uri
            box.Paint += (s, e) =>
            {
                var p = (Control)s;
                bool act = (int)p.Tag == navActiveGroup;
                using (var pen = new Pen(act ? NavSelBack : NavLine))
                {
                    e.Graphics.DrawRectangle(pen, 0, 0, p.Width - 1, p.Height - 1);
                    if (act) e.Graphics.DrawRectangle(pen, 1, 1, p.Width - 3, p.Height - 3);
                    if (p.Controls.Count > 0) { int x = p.Controls[0].Right; e.Graphics.DrawLine(pen, x, 0, x, p.Height - 1); }
                }
            };
            navBoxes.Add(box);
            return box;
        }

        // lățimile tab-urilor din nou (alt font, pictogramele apărute după pornire)
        internal void RemeasureNav()
        {
            var bold = new Font(Font, FontStyle.Bold);
            foreach (NavButton b in navButtons) b.Width = b.MeasureWidth(bold);
        }

        // culorile navigării pentru tema de acum
        void ApplyNavTheme()
        {
            foreach (var bx in navBoxes) bx.BackColor = Theme.Work;
            lblNavStatus.BackColor = Theme.Work; lblNavStatus.Line = NavLine;
            foreach (var b in new[] { btnNavHelp })
            {
                b.BackColor = Theme.Work; b.ForeColor = NavGroupText;
                b.FlatAppearance.BorderColor = NavLine; b.FlatAppearance.MouseOverBackColor = Theme.ButtonHover;
            }
            navActiveGroup = -1; SyncNav();
            foreach (NavButton b in navButtons) b.ThemeChanged();
            nav.Invalidate(true);
        }

        string NavTipText(int idx, string activity)
        {
            int g = NavGroupOf(idx);
            string t = NavGroupNames[g] + " › " + tabs.TabPages[idx].Text + (activity != null ? "\n" + activity : "") + "\n(Ctrl+Tab = tabul următor";
            if (idx > 0) t += "; click dreapta = fereastră separată";
            return t + ")";
        }

        static int NavGroupOf(int idx)
        {
            for (int g = 0; g < NavGroupTabs.Length; g++) if (Array.IndexOf(NavGroupTabs[g], idx) >= 0) return g;
            return 0;
        }

        NavButton NavButtonFor(int idx)
        {
            foreach (var b in navButtons) if ((int)b.Tag == idx) return (NavButton)b;
            return null;
        }

        // Ctrl+Tab / Ctrl+Shift+Tab: în ordinea din navigare
        void NavStep(int dir)
        {
            var order = new List<int>();
            foreach (var g in NavGroupTabs) foreach (int i in g) if (i < tabs.TabPages.Count) order.Add(i);
            if (order.Count == 0) return;
            int k = order.IndexOf(tabs.SelectedIndex);
            k = k < 0 ? 0 : (k + dir + order.Count) % order.Count;
            tabs.SelectedIndex = order[k];
        }

        void SyncNav()
        {
            navSync = true;
            try { foreach (var b in navButtons) { bool on = (int)b.Tag == tabs.SelectedIndex; if (b.Checked != on) b.Checked = on; } }
            finally { navSync = false; }
            int act = tabs.SelectedIndex >= 0 ? NavGroupOf(tabs.SelectedIndex) : -1;
            if (act == navActiveGroup) return;
            navActiveGroup = act;
            for (int g = 0; g < navGroupLabels.Count; g++)
            {
                navGroupLabels[g].BackColor = g == act ? NavGroupActiveBack : NavGroupBack;
                navGroupLabels[g].ForeColor = g == act ? Color.White : NavGroupText;
            }
            foreach (var bx in navBoxes) bx.Invalidate();
        }

        // ---------- starea conexiunii principale, în dreapta navigării ----------

        void UpdateNavStatus()
        {
            if (lblNavStatus == null) return;
            Color col;
            string txt = NavStatusText(out col);
            if (lblNavStatus.Text != txt)
            {
                lblNavStatus.Text = txt;
                int w = Math.Min(Theme.S(340), Math.Max(Theme.S(140), TextRenderer.MeasureText(txt, lblNavStatus.Font).Width + Theme.S(22)));
                if (lblNavStatus.Width != w) lblNavStatus.Width = w;
                navTip.SetToolTip(lblNavStatus, (Connected ? lblConn.Text : txt) + "\nConexiunea principală (cea de la Citire / scriere). Click: mergi la Citire / scriere.");
            }
            if (lblNavStatus.ForeColor != col) lblNavStatus.ForeColor = col;
        }

        // scurt, ca să încapă lângă tab-uri: „● 192.168.5.143:502 · 12 / 12 OK · 38 ms”, „○ COM5 19200 8E1 · citirea oprită”
        string NavStatusText(out Color col)
        {
            if (ReadOnlyMode) return "🔒 " + NavStatusCore(out col);
            return NavStatusCore(out col);
        }

        string NavStatusCore(out Color col)
        {
            if (!Connected) { col = Ui.Muted; return "○ Neconectat"; }
            col = lblConn.ForeColor;
            string where = connDescription.StartsWith("TCP ") ? connDescription.Substring(4) : connDescription;
            // nu lblLinkStats.Visible: pe Terminal / Slave bara principală e ascunsă și eticheta ar spune „invizibil”
            bool stats = lblLinkStats != null && (poller.Running || poller.Busy) && poller.Cycles > 0 && lblLinkStats.Text.Length > 0;
            string what;
            switch (link)
            {
                case Link.Lost: return "⚠ " + where + " · legătura pierdută";
                case Link.Silent: what = "niciun răspuns"; break;
                case Link.Talking: what = null; break;
                default: what = poller.Running ? "aștept răspuns" : null; break;
            }
            string sym = link == Link.Talking || link == Link.Silent ? "●" : "○";
            string tail = stats ? lblLinkStats.Text.TrimStart('●', ' ') : what ?? (poller.Running ? "" : "citirea oprită");
            if (stats && lblLinkStats.ForeColor != Ui.Ok && col == Ui.Ok) col = lblLinkStats.ForeColor;
            if (what != null && stats) tail = what + "  ·  " + tail;
            return sym + " " + where + (tail.Length > 0 ? "  ·  " + tail : "");
        }

        // ---------- semne de activitate pe tab-uri ----------

        void UpdateNavBadges()
        {
            if (navButtons.Count == 0) return;
            // Citire / scriere: câte rânduri nu răspund, cât merge citirea
            int errs = 0;
            if (poller.Running) lock (tagsLock) foreach (var t in tags) if (t.Error && !t.Paused) errs++;
            if (poller.Running && errs == 0 && limitsOut > 0)
                SetNavBadge(0, limitsOut.ToString(CultureInfo.InvariantCulture), BadgeLimit, Ui.Count(limitsOut, "valoare în afara pragurilor", "valori în afara pragurilor"));
            else SetNavBadge(0, errs > 0 ? errs.ToString(CultureInfo.InvariantCulture) : null, BadgeRed,
                errs > 0 ? Ui.Count(errs, "rând nu răspunde", "rânduri nu răspund") : null);
            // Grafic: logarea în fișier merge
            SetNavBadge(1, logWriter != null ? "" : null, BadgeRed, logWriter != null ? "Logarea în fișier merge" : null);
            // Dispozitive / Registre: căutare în curs, cu procentul
            SetNavBadge(2, scanning ? Percent(pbScan) : null, BadgeAmber, scanning ? "Căutare în curs: " + Percent(pbScan) : null);
            SetNavBadge(3, scan != null ? Percent(pbRs) : null, BadgeAmber, scan != null ? "Căutare registre în curs: " + Percent(pbRs) : null);
            // Terminal: legătura lui e deschisă
            SetNavBadge(5, termLink != null ? "" : null, BadgeGreen, termLink != null ? "Terminalul e conectat" : null);
            // Slave: pornit, cu numărul de mastere conectate (pe TCP)
            string sb = null, st = null;
            if (slave != null)
            {
                int n = slave.ClientCount;
                sb = n > 0 ? n.ToString(CultureInfo.InvariantCulture) : "";
                st = "Slave pornit" + (n > 0 ? " · " + Ui.Count(n, "master conectat", "mastere conectate") : "");
            }
            SetNavBadge(6, sb, BadgeGreen, st);
        }

        static string Percent(ProgressBar pb)
        {
            if (pb == null || pb.Maximum <= 0) return "…";
            return (int)Math.Min(100, Math.Round(100.0 * pb.Value / pb.Maximum)) + "%";
        }

        void SetNavBadge(int idx, string badge, Color col, string activity)
        {
            var b = NavButtonFor(idx);
            if (b == null) return;
            if (b.Badge == badge && (badge == null || b.BadgeColor == col)) return;
            b.SetBadge(badge, col);
            navTip.SetToolTip(b, NavTipText(idx, activity));
        }

        // ---------- tab-uri în fereastră separată ----------

        readonly Dictionary<int, Form> detachedForms = new Dictionary<int, Form>();
        readonly Dictionary<int, Rectangle> detachBounds = new Dictionary<int, Rectangle>();
        readonly Dictionary<int, Control> detachPlaceholders = new Dictionary<int, Control>();
        List<int> detachPending = new List<int>();

        bool IsDetached(int idx) { return detachedForms.ContainsKey(idx); }

        void ShowNavMenu(NavButton b, Point at)
        {
            int idx = (int)b.Tag;
            var m = new ContextMenuStrip();
            if (idx == 0) m.Items.Add(new ToolStripMenuItem("Citire / scriere rămâne în fereastra principală") { Enabled = false });
            else if (IsDetached(idx))
            {
                m.Items.Add("Arată fereastra „" + NavNames[idx] + "”", null, (s, e) => ShowDetached(idx));
                m.Items.Add("Adu înapoi în fereastra principală", null, (s, e) => detachedForms[idx].Close());
            }
            else m.Items.Add("Deschide „" + NavNames[idx] + "” în fereastră separată", null, (s, e) => DetachTab(idx));
            m.Closed += (s, e) => BeginInvoke((Action)(() => m.Dispose()));
            m.Show(b, at);
        }

        WrapFlow ConnRowOf(int idx)
        {
            if (ownConnPages.Length == 2 && idx < tabs.TabPages.Count)
            {
                if (tabs.TabPages[idx] == ownConnPages[0]) return termConnRow;
                if (tabs.TabPages[idx] == ownConnPages[1]) return slaveConnRow;
            }
            return null;
        }

        static bool OnSomeScreen(Rectangle r)
        {
            foreach (var s in Screen.AllScreens)
            {
                var i = Rectangle.Intersect(s.WorkingArea, r);
                if (i.Width >= 120 && i.Height >= 60) return true;
            }
            return false;
        }

        internal Form DetachTab(int idx)
        {
            if (idx <= 0 || idx >= tabs.TabPages.Count || IsDetached(idx)) return null;
            var page = tabs.TabPages[idx];
            var f = new AppForm
            {
                KeepSize = true,
                Text = AboutForm.AppName + " – " + NavNames[idx], Icon = Icon, StartPosition = FormStartPosition.Manual,
                ShowInTaskbar = true, Font = Font, MinimumSize = new Size(520, 320)
            };
            Rectangle r;
            f.Bounds = detachBounds.TryGetValue(idx, out r) && OnSomeScreen(r) ? r
                : new Rectangle(Left + 60, Top + 60, Math.Max(760, Width * 2 / 3), Math.Max(480, Height * 2 / 3));
            var content = new Panel { Dock = DockStyle.Fill, Padding = page.Padding };
            var moved = new List<Control>();
            foreach (Control c in page.Controls) moved.Add(c);
            page.SuspendLayout(); content.SuspendLayout();
            foreach (var c in moved) content.Controls.Add(c);
            f.Controls.Add(content);
            // Terminal / Slave: bara lor de conexiune pleacă împreună cu tab-ul, sus în fereastra nouă
            var row = ConnRowOf(idx);
            if (row != null)
            {
                connHost.Controls.Remove(row);
                row.Dock = DockStyle.Top; row.Padding = new Padding(8, 4, 8, 4); row.Visible = true;
                f.Controls.Add(row);
            }
            var ph = BuildDetachedPlaceholder(idx);
            page.Controls.Add(ph);
            content.ResumeLayout(); page.ResumeLayout();
            detachedForms[idx] = f; detachPlaceholders[idx] = ph;
            f.ResizeEnd += (s, e) => { if (f.WindowState == FormWindowState.Normal) detachBounds[idx] = f.Bounds; };
            f.Move += (s, e) => { if (f.WindowState == FormWindowState.Normal && f.Visible) detachBounds[idx] = f.Bounds; };
            f.KeyPreview = true;
            f.KeyDown += (s, e) => { if (e.KeyCode == Keys.F1) { e.Handled = true; ShowManual(idx); } };
            f.FormClosing += (s, e) => { if (!e.Cancel) ReattachTab(idx, moved, row); };
            var nb = NavButtonFor(idx); if (nb != null) nb.Detached = true;
            UpdateConnBarMode();
            f.Show();
            Notify("„" + NavNames[idx] + "” e acum într-o fereastră separată. Închide fereastra ca să-l aduci înapoi.", Lv.Info, false);
            return f;
        }

        Control BuildDetachedPlaceholder(int idx)
        {
            var p = new Panel { Dock = DockStyle.Fill, BackColor = SystemColors.Window };
            var col = new FlowLayoutPanel { FlowDirection = FlowDirection.TopDown, AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink, WrapContents = false };
            col.Controls.Add(new Label { Text = "„" + NavNames[idx] + "” e într-o fereastră separată.", AutoSize = true, Font = new Font(Font.FontFamily, 11f, FontStyle.Bold), ForeColor = NavGroupText, Margin = new Padding(0, 0, 0, 6) });
            col.Controls.Add(new Label { Text = "O poți muta pe alt monitor. Când o închizi, tab-ul revine aici.", AutoSize = true, ForeColor = Ui.Muted, Margin = new Padding(0, 0, 0, 10) });
            var btns = new FlowLayoutPanel { AutoSize = true, WrapContents = false, Margin = new Padding(0) };
            var bShow = new Button { Text = "Arată fereastra", AutoSize = true };
            bShow.Click += (s, e) => ShowDetached(idx);
            var bBack = new Button { Text = "Adu înapoi aici", AutoSize = true };
            bBack.Click += (s, e) => { Form f; if (detachedForms.TryGetValue(idx, out f)) f.Close(); };
            btns.Controls.Add(bShow); btns.Controls.Add(bBack);
            col.Controls.Add(btns);
            p.Controls.Add(col);
            p.Resize += (s, e) => col.Location = new Point(Math.Max(10, (p.Width - col.Width) / 2), Math.Max(10, (p.Height - col.Height) / 3));
            return p;
        }

        void ShowDetached(int idx)
        {
            Form f;
            if (!detachedForms.TryGetValue(idx, out f) || f.IsDisposed) return;
            if (f.WindowState == FormWindowState.Minimized) f.WindowState = FormWindowState.Normal;
            f.Activate();
        }

        void ReattachTab(int idx, List<Control> moved, WrapFlow row)
        {
            if (!detachedForms.ContainsKey(idx)) return;
            detachedForms.Remove(idx);
            var page = tabs.TabPages[idx];
            page.SuspendLayout();
            Control ph;
            if (detachPlaceholders.TryGetValue(idx, out ph)) { page.Controls.Remove(ph); ph.Dispose(); detachPlaceholders.Remove(idx); }
            foreach (var c in moved) if (!c.IsDisposed) page.Controls.Add(c);
            page.ResumeLayout();
            if (row != null && !row.IsDisposed)
            {
                if (row.Parent != null) row.Parent.Controls.Remove(row);
                row.Dock = DockStyle.Top; row.Padding = connFlow.Padding; row.Visible = false;
                connHost.Controls.Add(row);
            }
            var nb = NavButtonFor(idx); if (nb != null) nb.Detached = false;
            UpdateConnBarMode();
        }

        // la închiderea programului: setările s-au salvat deja (cu lista ferestrelor), închidem ferestrele separate
        void CloseDetachedWindows()
        {
            foreach (var f in new List<Form>(detachedForms.Values)) try { f.Close(); } catch { }
        }

        void RestoreDetached()
        {
            var l = detachPending; detachPending = new List<int>();
            foreach (int idx in l) try { DetachTab(idx); } catch { }
            if (l.Count > 0) Activate();
        }

        void SaveNavSettings(Dictionary<string, string> d)
        {
            var ids = new List<int>(detachedForms.Keys); ids.Sort();
            d["nav.detached"] = string.Join(",", ids.ConvertAll(i => i.ToString(CultureInfo.InvariantCulture)).ToArray());
            foreach (var kv in detachBounds)
                d["nav.bounds." + kv.Key] = kv.Value.X + "," + kv.Value.Y + "," + kv.Value.Width + "," + kv.Value.Height;
        }

        void LoadNavSettings(Dictionary<string, string> d)
        {
            string v;
            for (int i = 1; i < NavNames.Length; i++)
                if (d.TryGetValue("nav.bounds." + i, out v))
                {
                    var p = v.Split(',');
                    int x, y, w, h;
                    if (p.Length == 4 && int.TryParse(p[0], out x) && int.TryParse(p[1], out y) && int.TryParse(p[2], out w) && int.TryParse(p[3], out h) && w >= 300 && h >= 200)
                        detachBounds[i] = new Rectangle(x, y, w, h);
                }
            detachPending = new List<int>();
            if (d.TryGetValue("nav.detached", out v))
                foreach (var s in v.Split(','))
                {
                    int i;
                    if (int.TryParse(s, out i) && i > 0 && i < NavNames.Length && !detachPending.Contains(i)) detachPending.Add(i);
                }
        }
    }

    // Starea conexiunii principale, în dreapta navigării: chenar subțire și text pe mijloc, pe verticală
    class NavPill : Control
    {
        public Color Line = Color.Gray;

        public NavPill()
        {
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
            SetStyle(ControlStyles.Selectable, false);
            BackColor = Theme.Work; Cursor = Cursors.Hand;
        }

        protected override void OnTextChanged(EventArgs e) { Invalidate(); base.OnTextChanged(e); }
        protected override void OnForeColorChanged(EventArgs e) { Invalidate(); base.OnForeColorChanged(e); }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            g.Clear(BackColor);
            using (var p = new Pen(Line)) g.DrawRectangle(p, 0, 0, Width - 1, Height - 1);
            TextRenderer.DrawText(g, Text, Font, new Rectangle(9, 0, Math.Max(1, Width - 16), Height), ForeColor, BackColor,
                TextFormatFlags.VerticalCenter | TextFormatFlags.Left | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix | TextFormatFlags.SingleLine);
        }
    }

    // Un tab din bara de navigare: pictogramă, nume și, în dreapta, semnul de activitate (punct sau pastilă cu text).
    // Desenat de mână, ca să arate la fel peste tot și să nu își schimbe lățimea.
    class NavButton : RadioButton
    {
        public char Glyph;
        public int BadgeRoom;
        public string Badge;               // null = nimic; "" = punct; altfel text în pastilă (3, 45%)
        public Color BadgeColor = Color.Empty;
        bool detached, hot;
        Image icoNormal, icoSel;
        static Font badgeFont;
        static int PadX { get { return Theme.S(9); } }
        static int IconPx { get { return Theme.S(16); } }
        static int IconGap { get { return Theme.S(5); } }
        static readonly Color SelBack = Theme.BrandCyan;
        static Color HoverBack { get { return Theme.Dark ? Color.FromArgb(50, 60, 76) : Color.FromArgb(230, 247, 253); } }
        static Color IconColor { get { return Theme.Dark ? Color.FromArgb(205, 210, 218) : Color.FromArgb(30, 30, 30); } }
        public void ThemeChanged() { icoNormal = null; BackColor = Theme.Work; Invalidate(); }

        public NavButton()
        {
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
            Appearance = Appearance.Button; AutoSize = false; FlatStyle = FlatStyle.Flat; FlatAppearance.BorderSize = 0;
            Margin = new Padding(0); Padding = new Padding(0); Cursor = Cursors.Hand; BackColor = SystemColors.Window; UseVisualStyleBackColor = false;
        }

        public bool Detached { get { return detached; } set { if (detached == value) return; detached = value; Invalidate(); } }

        bool HasIcon { get { return Glyph != '\0' && Glyphs.Available; } }

        public int MeasureWidth(Font bold)
        {
            int w = PadX * 2 + TextRenderer.MeasureText(Text, bold).Width + Theme.S(BadgeRoom);
            if (HasIcon) w += IconPx + IconGap;
            return w;
        }

        public void SetBadge(string text, Color col) { Badge = text; BadgeColor = col; Invalidate(); }

        protected override void OnMouseEnter(EventArgs e) { hot = true; Invalidate(); base.OnMouseEnter(e); }
        protected override void OnMouseLeave(EventArgs e) { hot = false; Invalidate(); base.OnMouseLeave(e); }
        protected override void OnCheckedChanged(EventArgs e) { Invalidate(); base.OnCheckedChanged(e); }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            var back = Checked ? SelBack : hot ? HoverBack : Theme.Work;
            var fore = Checked ? Color.Black : Theme.Text;
            g.Clear(back);
            int room = Theme.S(BadgeRoom);
            int left = PadX, right = Width - PadX - room;
            int tw = TextRenderer.MeasureText(Text, Font).Width;
            int cw = tw + (HasIcon ? IconPx + IconGap : 0);
            // 1.17.1: același loc cu și fără semn, ca numele să nu sară când apare sau dispare un număr
            int x = Math.Max(left, Math.Min((Width - cw) / 2, Width - PadX / 2 - room - Theme.S(2) - cw));
            if (HasIcon)
            {
                var img = Checked ? (icoSel ?? (icoSel = Glyphs.Make(Glyph, IconPx, Color.Black))) : (icoNormal ?? (icoNormal = Glyphs.Make(Glyph, IconPx, IconColor)));
                if (img != null) g.DrawImage(img, x, (Height - IconPx) / 2, IconPx, IconPx);
                x += IconPx + IconGap;
            }
            TextRenderer.DrawText(g, Text, Font, new Rectangle(x, 0, Math.Max(1, Width - x), Height), fore, back,
                TextFormatFlags.VerticalCenter | TextFormatFlags.Left | TextFormatFlags.NoPrefix | TextFormatFlags.SingleLine | TextFormatFlags.NoPadding);
            int zx = Width - PadX / 2 - room;   // zona semnului
            if (Badge != null) DrawBadge(g, new Rectangle(zx, 0, room, Height));
            else if (detached) TextRenderer.DrawText(g, "↗", Font, new Rectangle(zx, 0, room, Height), fore, back, TextFormatFlags.VerticalCenter | TextFormatFlags.HorizontalCenter | TextFormatFlags.NoPrefix);
            if (Focused && ShowFocusCues) ControlPaint.DrawFocusRectangle(g, new Rectangle(2, 2, Width - 4, Height - 4), fore, back);
        }

        void DrawBadge(Graphics g, Rectangle zone)
        {
            var old = g.SmoothingMode;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            // pe tab-ul ales (cyan), un semn tot cyan s-ar pierde: îl facem negru
            var fill = Checked && BadgeColor.ToArgb() == SelBack.ToArgb() ? Theme.BrandBlack : BadgeColor;
            var ink = fill.GetBrightness() > 0.4f && fill.ToArgb() != Theme.BrandRed.ToArgb() ? Color.Black : Color.White;
            using (var br = new SolidBrush(fill))
            using (var edge = new Pen(Color.White, 1.5f))
            {
                if (Badge.Length == 0)
                {
                    int d = Theme.S(9);
                    var r = new Rectangle(zone.X + (zone.Width - d) / 2, zone.Y + (zone.Height - d) / 2, d, d);
                    g.FillEllipse(br, r);
                    if (Checked) g.DrawEllipse(edge, r);
                }
                else
                {
                    if (badgeFont == null) badgeFont = new Font(SystemFonts.DefaultFont.FontFamily, 7f, FontStyle.Bold);
                    var sz = TextRenderer.MeasureText(Badge, badgeFont, Size.Empty, TextFormatFlags.NoPadding);
                    int bh = Theme.S(15), bw = Math.Max(bh, sz.Width + Theme.S(8));
                    var r = new Rectangle(zone.X + Math.Max(0, (zone.Width - bw) / 2), zone.Y + (zone.Height - bh) / 2, Math.Min(bw, zone.Width), bh);
                    using (var path = Pill(r))
                    {
                        g.FillPath(br, path);
                        if (Checked) g.DrawPath(edge, path);
                    }
                    TextRenderer.DrawText(g, Badge, badgeFont, r, ink, fill, TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding | TextFormatFlags.NoPrefix);
                }
            }
            g.SmoothingMode = old;
        }

        static GraphicsPath Pill(Rectangle r)
        {
            var p = new GraphicsPath();
            int d = r.Height;
            p.AddArc(r.X, r.Y, d, d, 90, 180);
            p.AddArc(r.Right - d, r.Y, d, d, 270, 180);
            p.CloseFigure();
            return p;
        }
    }
}
