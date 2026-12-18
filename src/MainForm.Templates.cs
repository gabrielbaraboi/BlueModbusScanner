using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Windows.Forms;

namespace ModbusScanner
{
    // Șabloane de liste: se salvează automat în %APPDATA%\BlueModbusScanner\Liste\<nume>.mbl
    // „Salvează listă…” cere doar numele; „Deschide listă ▾” arată șabloanele salvate.
    partial class MainForm
    {
        string currentTemplate = "";   // numele ultimului șablon deschis / salvat (apare în titlu)
        string currentPath = "";       // fișierul lui: Ctrl+S salvează direct aici
        string savedListText;          // lista așa cum e în fișier – dacă diferă, titlul arată „*”

        // lista vine din / s-a salvat în acest fișier
        void SetCurrentList(string path)
        {
            currentPath = path ?? "";
            currentTemplate = currentPath.Length > 0 ? Path.GetFileNameWithoutExtension(currentPath) : "";
            savedListText = currentPath.Length > 0 ? ListText() : null;
            if (currentPath.Length == 0) currentListConn = null;
            UpdateTitle();
        }

        bool ListDirty { get { return currentPath.Length > 0 && savedListText != null && ListText() != savedListText; } }

        // la pornire: comparăm lista regăsită cu fișierul șablonului, ca „*” să fie corect
        void RestoreCurrentList(string path)
        {
            if (string.IsNullOrEmpty(path) && currentTemplate.Length > 0) path = TemplatePath(currentTemplate);
            currentPath = path ?? "";
            savedListText = null;
            try { if (currentPath.Length > 0 && File.Exists(currentPath)) { savedListText = TagIO.Serialize(TagIO.Load(currentPath)); currentListConn = TagIO.ReadConnection(currentPath); } } catch { }
            UpdateTitle();
        }

        // A1: Ctrl+S – direct în fișierul deschis; fără fișier, întreabă numele
        void SaveCurrent()
        {
            int count; lock (tagsLock) count = tags.Count;
            if (currentPath.Length == 0) { SaveTemplate(); return; }
            if (count == 0) { Notify("Lista e goală – nu o salvez peste „" + currentTemplate + "”. Folosește Salvează ca… dacă vrei asta.", Lv.Warn, false); return; }
            try
            {
                lock (tagsLock) TagIO.Save(currentPath, tags, currentListConn);   // B5: păstrează conexiunea din fișier
                savedListText = ListText();
                UpdateTitle();
                Notify("Salvat în „" + currentTemplate + "”  (" + Ui.Count(count, "registru", "registre") + ")  ·  Ctrl+Shift+S = salvează ca…");
            }
            catch (Exception ex) { Notify("Nu pot salva „" + currentTemplate + "”: " + ex.Message, Lv.Error); MessageBox.Show(this, ex.Message, "Eroare la salvare", MessageBoxButtons.OK, MessageBoxIcon.Error); }
        }

        void ShowSaveMenu(Control anchor)
        {
            var m = new ContextMenuStrip();
            var cur = new ToolStripMenuItem(currentPath.Length > 0 ? "Salvează în „" + currentTemplate + "”" + (ListDirty ? "" : "  (fără schimbări)") : "Salvează…", null, (s, e) => SaveCurrent())
                { ShortcutKeyDisplayString = "Ctrl+S" };
            if (currentPath.Length > 0 && !ListDirty) cur.Font = new Font(m.Font, FontStyle.Regular); else cur.Font = new Font(m.Font, FontStyle.Bold);
            m.Items.Add(cur);
            m.Items.Add(new ToolStripMenuItem("Salvează ca șablon nou…", null, (s, e) => SaveTemplate()) { ShortcutKeyDisplayString = "Ctrl+Shift+S" });
            m.Items.Add("Salvează în alt fișier…", null, (s, e) => SaveList());
            m.Closed += (s, e) => BeginInvoke((Action)(() => m.Dispose()));
            m.Show(anchor, new Point(0, anchor.Height));
        }

        static string TemplatesDir
        {
            get
            {
                var d = Path.Combine(Program.DataDir, "Liste");
                try { Directory.CreateDirectory(d); } catch { }
                return d;
            }
        }

        static string TemplatePath(string name) { return Path.Combine(TemplatesDir, name + ".mbl"); }

        static List<string> TemplateNames()
        {
            var l = new List<string>();
            try { foreach (var f in Directory.GetFiles(TemplatesDir, "*.mbl")) l.Add(Path.GetFileNameWithoutExtension(f)); } catch { }
            l.Sort(StringComparer.CurrentCultureIgnoreCase);
            return l;
        }

        static string CleanName(string s)
        {
            s = (s ?? "").Trim();
            foreach (var c in Path.GetInvalidFileNameChars()) s = s.Replace(c, '_');
            return s.Trim('.', ' ');
        }

        // ---------- deschidere: meniu cu șabloanele ----------

        void ShowOpenMenu(Control anchor)
        {
            var m = new ContextMenuStrip();
            var names = TemplateNames();
            if (names.Count == 0)
                m.Items.Add(new ToolStripMenuItem("(niciun șablon salvat încă)") { Enabled = false });
            foreach (var n in names)
            {
                string name = n;
                var it = new ToolStripMenuItem(name, null, (s, e) => LoadTemplate(name));
                if (name.Equals(currentTemplate, StringComparison.CurrentCultureIgnoreCase)) it.Font = new Font(m.Font, FontStyle.Bold);
                try { it.ToolTipText = "Salvat " + File.GetLastWriteTime(TemplatePath(name)).ToString("dd.MM.yyyy HH:mm"); } catch { }
                m.Items.Add(it);
            }
            m.Items.Add(new ToolStripSeparator());
            m.Items.Add("Din alt fișier…", null, (s, e) => OpenList());
            m.Items.Add("Deschide folderul cu șabloane", null, (s, e) =>
            {
                try { System.Diagnostics.Process.Start(TemplatesDir); } catch (Exception ex) { MessageBox.Show(this, ex.Message); }
            });
            if (names.Count > 0)
            {
                var del = new ToolStripMenuItem("Șterge un șablon");
                foreach (var n in names)
                {
                    string name = n;
                    del.DropDownItems.Add(name, null, (s, e) => DeleteTemplate(name));
                }
                m.Items.Add(del);
            }
            m.Closed += (s, e) => BeginInvoke((Action)(() => m.Dispose()));
            m.Show(anchor, new Point(0, anchor.Height));
        }

        void LoadTemplate(string name)
        {
            try
            {
                var l = TagIO.Load(TemplatePath(name));
                PushUndo("Deschide șablonul " + name);
                lock (tagsLock) { tags.Clear(); tags.AddRange(l); }
                RebuildGrid();
                SetCurrentList(TemplatePath(name));
                OfferListConnection(TemplatePath(name), name);   // B5
                Notify("Șablon deschis: " + name + "  (" + Ui.Count(l.Count, "registru", "registre") + ")");
            }
            catch (Exception ex) { Notify("Nu pot deschide șablonul „" + name + "”: " + ex.Message, Lv.Error); MessageBox.Show(this, ex.Message, "Eroare la deschidere", MessageBoxButtons.OK, MessageBoxIcon.Error); }
        }

        void DeleteTemplate(string name)
        {
            if (MessageBox.Show(this, "Ștergi șablonul „" + name + "”?\n(Lista din tabel rămâne neschimbată.)", "Șterge șablon",
                MessageBoxButtons.YesNo, MessageBoxIcon.Question) != DialogResult.Yes) return;
            try { File.Delete(TemplatePath(name)); if (string.Equals(TemplatePath(name), currentPath, StringComparison.OrdinalIgnoreCase)) SetCurrentList(""); Notify("Șablon șters: " + name, Lv.Info); }
            catch (Exception ex) { Notify("Nu pot șterge șablonul „" + name + "”: " + ex.Message, Lv.Error); MessageBox.Show(this, ex.Message, "Eroare la ștergere", MessageBoxButtons.OK, MessageBoxIcon.Error); }
        }

        // ---------- salvare: doar numele ----------

        void SaveTemplate()
        {
            int count; lock (tagsLock) count = tags.Count;
            if (count == 0) { Notify("Lista e goală – adaugă întâi registre, apoi salvează.", Lv.Warn, false); return; }

            using (var f = new AppForm())
            {
                f.Text = "Salvează lista ca șablon (Ctrl+Shift+S)";
                f.FormBorderStyle = FormBorderStyle.FixedDialog; f.MaximizeBox = false; f.MinimizeBox = false; f.ShowInTaskbar = false;
                f.StartPosition = FormStartPosition.CenterParent; f.Font = Font; f.AutoScaleMode = AutoScaleMode.Dpi;

                var t = Ui.Form2Col();
                var cb = new ComboBox { Width = 260, DropDownStyle = ComboBoxStyle.DropDown };
                foreach (var n in TemplateNames()) cb.Items.Add(n);
                cb.Text = currentTemplate;
                Ui.Row(t, "Nume șablon:", cb);
                var info = new Label
                {
                    AutoSize = true, ForeColor = Ui.Muted, Margin = new Padding(3, 4, 3, 8),
                    Text = count + " registre. Se salvează în:\n" + TemplatesDir + "\nAlege un nume din listă ca să-l suprascrii."
                };
                t.Controls.Add(info); t.SetColumnSpan(info, 2);
                // B5: opțional, și conexiunea – un coleg care deschide șablonul o poate aplica dintr-un click
                var connText = CurrentConnText();
                var cs = ConnParse(connText);
                var chkConn = new CheckBox { AutoSize = true, Margin = new Padding(3, 0, 3, 6), Enabled = cs != null,
                    Text = cs != null ? "Salvează și conexiunea: " + cs.Describe() : "Salvează și conexiunea (alege-o întâi în bara de sus)",
                    Checked = cs != null && currentListConn != null };
                t.Controls.Add(chkConn); t.SetColumnSpan(chkConn, 2);

                var btns = new FlowLayoutPanel { AutoSize = true, FlowDirection = FlowDirection.RightToLeft, Dock = DockStyle.Fill, Margin = new Padding(0, 6, 0, 0) };
                var bCancel = new Button { Text = "Anulează", AutoSize = true, DialogResult = DialogResult.Cancel };
                var bOk = new Button { Text = "Salvează", AutoSize = true };
                var bOther = new Button { Text = "În alt loc…", AutoSize = true, Margin = new Padding(3, 3, 24, 3) };
                btns.Controls.Add(bCancel); btns.Controls.Add(bOk); btns.Controls.Add(bOther);
                t.Controls.Add(btns); t.SetColumnSpan(btns, 2);
                f.Controls.Add(t);
                f.AcceptButton = bOk; f.CancelButton = bCancel;

                bOther.Click += (s, e) => { f.DialogResult = DialogResult.Cancel; BeginInvoke((Action)SaveList); };
                bOk.Click += (s, e) =>
                {
                    var name = CleanName(cb.Text);
                    if (name.Length == 0) { MessageBox.Show(f, "Scrie un nume pentru șablon.", f.Text); cb.Focus(); return; }
                    var path = TemplatePath(name);
                    if (File.Exists(path) && !name.Equals(currentTemplate, StringComparison.CurrentCultureIgnoreCase) &&
                        MessageBox.Show(f, "Există deja șablonul „" + name + "”. Îl suprascrii?", f.Text,
                            MessageBoxButtons.YesNo, MessageBoxIcon.Question) != DialogResult.Yes) return;
                    try
                    {
                        currentListConn = chkConn.Checked ? connText : null;
                        lock (tagsLock) TagIO.Save(path, tags, currentListConn);
                        SetCurrentList(path);
                        Notify("Șablon salvat: " + name + "  (" + Ui.Count(count, "registru", "registre") + ")");
                        f.DialogResult = DialogResult.OK;
                    }
                    catch (Exception ex) { Notify("Nu pot salva șablonul „" + name + "”: " + ex.Message, Lv.Error); MessageBox.Show(f, ex.Message, "Eroare la salvare", MessageBoxButtons.OK, MessageBoxIcon.Error); }
                };
                Ui.Fit(f, t);
                f.ShowDialog(this);
            }
        }
    }
}
