using System;
using System.Collections.Generic;
using System.Drawing;
using System.Windows.Forms;

namespace ModbusScanner
{
    // B6 (1.17): Ctrl+K – scrii ce vrei să faci („prag”, „export”, „tensiune”) și apeși Enter.
    public partial class MainForm
    {
        class Cmd
        {
            public string Name, Words, Keys; public Action Run; public Func<string> Why;   // Why: de ce nu se poate acum (null = se poate)
            public Cmd(string name, string keys, string words, Action run, Func<string> why = null) { Name = name; Keys = keys; Words = words; Run = run; Why = why; }
        }

        List<Cmd> BuildCommands()
        {
            var l = new List<Cmd>();
            Func<string> conn = () => Connected ? null : "conectează-te întâi";
            Func<string> sel = () => SelectedTags().Count > 0 ? null : "alege întâi un rând";
            Func<string> both = () => conn() ?? sel();
            Func<string> write = () => ReadOnlyMode ? "„Doar citire” e bifat" : both();
            Action<int, Action> on = null; on = (tab, a) => { tabs.SelectedIndex = tab; a(); };

            l.Add(new Cmd(Connected ? "Deconectează" : "Conectează", "", "conexiune com port ip", ToggleConnect));
            l.Add(new Cmd("Asistent de conectare…", "", "wizard pornire ajutor", ShowWizard));
            l.Add(new Cmd("Conexiuni recente…", "", "istoric ip com", ShowRecentMenu));
            l.Add(new Cmd(poller.Running ? "Oprește citirea" : "Pornește citirea", "F5", "start stop ciclu", () => { if (poller.Running) StopPolling(); else StartPolling(); }, conn));
            l.Add(new Cmd("Citește o dată", "F6", "refresh", ReadOnce, conn));
            l.Add(new Cmd("Citește acum rândurile selectate", "", "", ReadSelectedNow, both));
            l.Add(new Cmd("Opțiuni de citire și scriere…", "", "grupare reincercari fc16 setari", () => on(0, ShowReadOptions)));
            l.Add(new Cmd(ReadOnlyMode ? "Permite scrierea (scoate Doar citire)" : "Doar citire", "", "blocheaza scrierea protectie lacat", () => chkReadOnly.Checked = !chkReadOnly.Checked));

            l.Add(new Cmd("Adaugă registre…", "Ctrl+N", "nou rand", () => on(0, AddTags)));
            l.Add(new Cmd("Șterge rândurile selectate", "Del", "", () => on(0, DeleteSelected), sel));
            l.Add(new Cmd("Duplică pentru alte slave ID-uri…", "Ctrl+D", "copiaza", () => on(0, DuplicateSelected), sel));
            l.Add(new Cmd("Anulează ultima schimbare", "Ctrl+Z", "undo inapoi", Undo, () => UndoText != null ? null : "nimic de anulat"));
            l.Add(new Cmd("Refă", "Ctrl+Y", "redo", Redo, () => RedoText != null ? null : "nimic de refăcut"));
            l.Add(new Cmd("Pune pe pauză rândurile selectate", "", "opreste citirea", () => SetPaused(true), sel));
            l.Add(new Cmd("Reia citirea rândurilor selectate", "", "pauza", () => SetPaused(false), sel));
            l.Add(new Cmd("Resetează min / max", "", "minim maxim", () => { foreach (var t in SelectedTags()) t.ResetMinMax(); Notify("Min / max resetat"); }, sel));
            l.Add(new Cmd("Praguri…", "", "limite alarma domeniu normal", AskLimits, sel));
            l.Add(new Cmd("Numele biților…", "", "stare status word bit", EditBitNames, sel));
            l.Add(new Cmd("Grup…", "", "grupeaza nume", AskGroup, sel));
            l.Add(new Cmd("Grupează după slave ID", "", "grupuri", () => on(0, () => SetGroupMode(1))));
            l.Add(new Cmd("Grupează după numele grupului", "", "grupuri", () => on(0, () => SetGroupMode(2))));
            l.Add(new Cmd("Fără grupuri", "", "degrupeaza", () => on(0, () => SetGroupMode(0)), () => groupMode > 0 ? null : "tabelul nu e grupat"));
            l.Add(new Cmd("Filtrează tabelul", "Ctrl+F", "cauta rand", () => { tabs.SelectedIndex = 0; tbFilter.Focus(); tbFilter.SelectAll(); }));
            l.Add(new Cmd(chkOnlyErr.Checked ? "Arată toate rândurile" : "Arată doar rândurile cu erori", "", "filtru", () => on(0, () => chkOnlyErr.Checked = !chkOnlyErr.Checked)));
            l.Add(new Cmd("Instantaneu cu valorile de acum", "", "compara snapshot ce s-a schimbat", () => on(0, TakeSnapshot)));
            l.Add(new Cmd("Renunță la instantaneu", "", "compara snapshot", DropSnapshot, () => snap != null ? null : "nu e niciun instantaneu"));

            l.Add(new Cmd("Scriere…", "Ctrl+Enter", "scrie valoare registru", () => OpenWrite(SelectedTag()), write));
            l.Add(new Cmd("Listă de scrieri cu rândurile selectate…", "", "reteta parametri mai multe aparate", () => ShowRecipe(SelectedTags())));
            l.Add(new Cmd("Comută coil (ON ↔ OFF)", "", "releu iesire", ToggleCoils, write));
            l.Add(new Cmd("Jurnalul scrierilor", "", "log scrieri", OpenWriteLog));
            l.Add(new Cmd("De ce nu merge?…", "", "eroare timeout diagnoza problema", () => ShowWhy(null)));
            l.Add(new Cmd("Găsește tipul după valoare…", "", "float ordine octeti", ShowTypeFinder, sel));
            l.Add(new Cmd("Identifică aparatul (FC43)…", "", "producator model versiune", IdentifySelected, both));
            l.Add(new Cmd("Test de linie…", "", "calitate rs485 erori crc", ShowLineTest));
            l.Add(new Cmd("Schema legăturii…", "", "gateway retea topologie unde se rupe diagnoza", ShowLinkMap));
            l.Add(new Cmd("Statistici pe slave ID…", "", "timeout procent raspuns", ShowSlaveStats));
            l.Add(new Cmd("Istoricul evenimentelor", "", "mesaje erori", ShowHistory));

            l.Add(new Cmd("Deschide o listă…", "Ctrl+O", "sablon fisier", () => { tabs.SelectedIndex = 0; ShowOpenMenu(btnOpenList); }));
            l.Add(new Cmd("Salvează lista", "Ctrl+S", "sablon fisier", () => SaveCurrent()));
            l.Add(new Cmd("Salvează ca șablon nou…", "Ctrl+Shift+S", "lista fisier", () => SaveTemplate()));
            l.Add(new Cmd("Lipește registre din Excel", "Ctrl+V", "import tabel", () => on(0, PasteFromClipboard)));
            l.Add(new Cmd("Importă din fișier CSV / TXT…", "", "excel tabel", ImportFileDialog));
            l.Add(new Cmd("Exportă harta registrelor pentru SCADA…", "", "excel xlsx", ExportHarta));
            l.Add(new Cmd("Exportă tabelul cu valorile citite…", "", "excel xlsx raport", ExportValues));
            l.Add(new Cmd("Copiază tot tabelul", "", "excel clipboard", CopyAllTags));

            l.Add(new Cmd("Pune rândurile selectate pe grafic", "", "trend", () => SetChartSelected(true), sel));
            l.Add(new Cmd("Salvează graficul ca imagine…", "", "png poza", () => on(1, SaveChartImage)));
            l.Add(new Cmd("Copiază graficul ca imagine", "", "png poza clipboard", () => on(1, CopyChartImage)));
            l.Add(new Cmd(chkZones.Checked ? "Ascunde pragurile pe grafic" : "Arată pragurile pe grafic", "", "zona normala limite", () => on(1, () => chkZones.Checked = !chkZones.Checked)));
            l.Add(new Cmd("Axe după unitate pe grafic", "", "a doua axa", () => on(1, AxesByUnit)));
            l.Add(new Cmd(logWriter == null ? "Pornește logarea CSV" : "Oprește logarea CSV", "", "inregistrare fisier", () => { tabs.SelectedIndex = 1; if (logWriter == null) StartLogging(); else StopLogging(); }));
            l.Add(new Cmd("Afișaj mare (rândurile selectate)", "F11", "ecran cifre cadrane", ShowBigDisplay, sel));

            l.Add(new Cmd(detailOn ? "Ascunde panoul de detalii" : "Arată panoul de detalii", "Ctrl+I", "dreapta lateral", () => on(0, () => SetDetail(!detailOn))));
            for (int i = 0; i < 3; i++) { int d = i; if (d != density) l.Add(new Cmd(DensityNames[i], "", "aspect densitate inaltime", () => SetDensity(d))); }
            l.Add(new Cmd(animUser ? "Oprește animațiile" : "Pornește animațiile", "", "aspect miscare", () => SetAnimations(!animUser)));
            l.Add(new Cmd("Alege coloanele tabelului…", "", "arata ascunde coloana", () => { tabs.SelectedIndex = 0; headerMenu.Show(grid, new Point(Theme.S(40), Theme.S(30))); }));
            for (int c = 0; c < grid.Columns.Count; c++)
            {
                if (c == ColName || c == ColValue || c == ColDiff) continue;
                int col = c; var title = c == ColChart ? "Grafic" : grid.Columns[c].HeaderText;
                l.Add(new Cmd((grid.Columns[c].Visible ? "Ascunde coloana " : "Arată coloana ") + title, "", "", () => on(0, () => SetColumnVisible(col, !grid.Columns[col].Visible))));
            }
            for (int i = 0; i < NavNames.Length; i++) { int x = i; l.Add(new Cmd("Mergi la " + NavNames[i], "", "tab " + NavGroupNames[NavGroupOf(i)], () => tabs.SelectedIndex = x)); }
            l.Add(new Cmd("Manualul, la secțiunea deschisă", "F1", "ajutor help pdf", () => ShowManual(tabs.SelectedIndex)));
            l.Add(new Cmd("Caută actualizări…", "", "versiune noua update instaleaza", CheckUpdateFromMenu));
            l.Add(new Cmd("Despre program", "", "versiune", ShowAbout));

            // și registrele din listă
            Tag[] arr; lock (tagsLock) arr = tags.ToArray();
            foreach (var t in arr) { var x = t; l.Add(new Cmd(t.DisplayName, "ID " + t.Slave + " · " + AreaInfo.Short(t.Area) + " " + t.Address, "registru " + Ui.Modicon(t.Area, t.Address) + " " + t.Group, () => { if (FilterActive) { tbFilter.Text = ""; chkOnlyErr.Checked = false; snapOnlyChanged = false; ApplyFilter(); } SelectRow(x); grid.Focus(); })); }
            return l;
        }

        // toate cuvintele trebuie să apară; întâi potrivirile din nume, la început de cuvânt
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
                Text = "Caută o comandă sau un registru"; FormBorderStyle = FormBorderStyle.FixedToolWindow; ShowInTaskbar = false; KeyPreview = true;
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
                Deactivate += (s, e) => { if (!closing) CloseLater(false); };   // la fel ca ⚙ Citire: întâi se mută focusul, apoi se închide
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
