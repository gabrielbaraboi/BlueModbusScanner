using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Windows.Forms;

namespace ModbusScanner
{
    // List templates: saved automatically in %APPDATA%\BlueModbusScanner\Liste\<name>.mbl
    // “Save list…” only asks for the name; “Open list ▾” shows the saved templates.
    partial class MainForm
    {
        string currentTemplate = "";   // name of the last template opened / saved (shown in the title)
        string currentPath = "";       // its file: Ctrl+S saves straight here
        string savedListText;          // the list as it is in the file – if different, the title shows “*”

        // the list comes from / was saved to this file
        void SetCurrentList(string path)
        {
            currentPath = path ?? "";
            currentTemplate = currentPath.Length > 0 ? Path.GetFileNameWithoutExtension(currentPath) : "";
            savedListText = currentPath.Length > 0 ? ListText() : null;
            if (currentPath.Length == 0) currentListConn = null;
            UpdateTitle();
        }

        bool ListDirty { get { return currentPath.Length > 0 && savedListText != null && ListText() != savedListText; } }

        // at start: the restored list is compared with the template file, so that “*” is right
        void RestoreCurrentList(string path)
        {
            if (string.IsNullOrEmpty(path) && currentTemplate.Length > 0) path = TemplatePath(currentTemplate);
            currentPath = path ?? "";
            savedListText = null;
            try { if (currentPath.Length > 0 && File.Exists(currentPath)) { savedListText = TagIO.Serialize(TagIO.Load(currentPath)); currentListConn = TagIO.ReadConnection(currentPath); } } catch { }
            UpdateTitle();
        }

        // A1: Ctrl+S – straight to the open file; without a file, asks for the name
        void SaveCurrent()
        {
            int count; lock (tagsLock) count = tags.Count;
            if (currentPath.Length == 0) { SaveTemplate(); return; }
            if (count == 0) { Notify(Lang.T("The list is empty – not saving it over “") + currentTemplate + Lang.T("”. Use Save as… if that is what you want."), Lv.Warn, false); return; }
            try
            {
                lock (tagsLock) TagIO.Save(currentPath, tags, currentListConn);   // B5: keeps the connection in the file
                savedListText = ListText();
                UpdateTitle();
                Notify(Lang.T("Saved to “") + currentTemplate + "”  (" + Ui.Count(count, Lang.T("register"), Lang.T("registers")) + Lang.T(")  ·  Ctrl+Shift+S = save as…"));
            }
            catch (Exception ex) { Notify(Lang.T("Cannot save “") + currentTemplate + "”: " + ex.Message, Lv.Error); MessageBox.Show(this, ex.Message, Lang.T("Save error"), MessageBoxButtons.OK, MessageBoxIcon.Error); }
        }

        void ShowSaveMenu(Control anchor)
        {
            var m = new ContextMenuStrip();
            var cur = new ToolStripMenuItem(currentPath.Length > 0 ? Lang.T("Save to “") + currentTemplate + "”" + (ListDirty ? "" : Lang.T("  (no changes)")) : Lang.T("Save…"), null, (s, e) => SaveCurrent())
                { ShortcutKeyDisplayString = "Ctrl+S" };
            if (currentPath.Length > 0 && !ListDirty) cur.Font = new Font(m.Font, FontStyle.Regular); else cur.Font = new Font(m.Font, FontStyle.Bold);
            m.Items.Add(cur);
            m.Items.Add(new ToolStripMenuItem(Lang.T("Save as a new template…"), null, (s, e) => SaveTemplate()) { ShortcutKeyDisplayString = "Ctrl+Shift+S" });
            m.Items.Add(Lang.T("Save to another file…"), null, (s, e) => SaveList());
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

        // ---------- opening: menu with the templates ----------

        void ShowOpenMenu(Control anchor)
        {
            var m = new ContextMenuStrip();
            var names = TemplateNames();
            if (names.Count == 0)
                m.Items.Add(new ToolStripMenuItem(Lang.T("(no template saved yet)")) { Enabled = false });
            foreach (var n in names)
            {
                string name = n;
                var it = new ToolStripMenuItem(name, null, (s, e) => LoadTemplate(name));
                if (name.Equals(currentTemplate, StringComparison.CurrentCultureIgnoreCase)) it.Font = new Font(m.Font, FontStyle.Bold);
                try { it.ToolTipText = Lang.T("Saved ") + File.GetLastWriteTime(TemplatePath(name)).ToString("dd.MM.yyyy HH:mm"); } catch { }
                m.Items.Add(it);
            }
            m.Items.Add(new ToolStripSeparator());
            m.Items.Add(Lang.T("Device library…"), null, (s, e) => ShowDeviceLibrary());
            m.Items.Add(Lang.T("From another file…"), null, (s, e) => OpenList());
            m.Items.Add(Lang.T("Open the templates folder"), null, (s, e) =>
            {
                try { System.Diagnostics.Process.Start(TemplatesDir); } catch (Exception ex) { MessageBox.Show(this, ex.Message); }
            });
            if (names.Count > 0)
            {
                var del = new ToolStripMenuItem(Lang.T("Delete a template"));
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
                PushUndo(Lang.T("Open template ") + name);
                lock (tagsLock) { tags.Clear(); tags.AddRange(l); }
                RebuildGrid();
                SetCurrentList(TemplatePath(name));
                OfferListConnection(TemplatePath(name), name);   // B5
                Notify(Lang.T("Template opened: ") + name + "  (" + Ui.Count(l.Count, Lang.T("register"), Lang.T("registers")) + ")");
            }
            catch (Exception ex) { Notify(Lang.T("Cannot open the template “") + name + "”: " + ex.Message, Lv.Error); MessageBox.Show(this, ex.Message, Lang.T("Open error"), MessageBoxButtons.OK, MessageBoxIcon.Error); }
        }

        void DeleteTemplate(string name)
        {
            if (MessageBox.Show(this, Lang.T("Delete the template “") + name + Lang.T("”?\n(The list in the table stays unchanged.)"), Lang.T("Delete template"),
                MessageBoxButtons.YesNo, MessageBoxIcon.Question) != DialogResult.Yes) return;
            try { File.Delete(TemplatePath(name)); if (string.Equals(TemplatePath(name), currentPath, StringComparison.OrdinalIgnoreCase)) SetCurrentList(""); Notify(Lang.T("Template deleted: ") + name, Lv.Info); }
            catch (Exception ex) { Notify(Lang.T("Cannot delete the template “") + name + "”: " + ex.Message, Lv.Error); MessageBox.Show(this, ex.Message, Lang.T("Delete error"), MessageBoxButtons.OK, MessageBoxIcon.Error); }
        }

        // ---------- saving: only the name ----------

        void SaveTemplate()
        {
            int count; lock (tagsLock) count = tags.Count;
            if (count == 0) { Notify(Lang.T("The list is empty – add registers first, then save."), Lv.Warn, false); return; }

            using (var f = new AppForm())
            {
                f.Text = Lang.T("Save the list as a template (Ctrl+Shift+S)");
                f.FormBorderStyle = FormBorderStyle.FixedDialog; f.MaximizeBox = false; f.MinimizeBox = false; f.ShowInTaskbar = false;
                f.StartPosition = FormStartPosition.CenterParent; f.Font = Font; f.AutoScaleMode = AutoScaleMode.Dpi;

                var t = Ui.Form2Col();
                var cb = new ComboBox { Width = 260, DropDownStyle = ComboBoxStyle.DropDown };
                foreach (var n in TemplateNames()) cb.Items.Add(n);
                cb.Text = currentTemplate;
                Ui.Row(t, Lang.T("Template name:"), cb);
                var info = new Label
                {
                    AutoSize = true, ForeColor = Ui.Muted, Margin = new Padding(3, 4, 3, 8),
                    Text = count + Lang.T(" registers. Saved in:\n") + TemplatesDir + Lang.T("\nChoose a name from the list to overwrite it.")
                };
                t.Controls.Add(info); t.SetColumnSpan(info, 2);
                // B5: optionally the connection too – a colleague who opens the template can apply it in one click
                var connText = CurrentConnText();
                var cs = ConnParse(connText);
                var chkConn = new CheckBox { AutoSize = true, Margin = new Padding(3, 0, 3, 6), Enabled = cs != null,
                    Text = cs != null ? Lang.T("Save the connection too: ") + cs.Describe() : Lang.T("Save the connection too (choose it first in the bar above)"),
                    Checked = cs != null && currentListConn != null };
                t.Controls.Add(chkConn); t.SetColumnSpan(chkConn, 2);

                var btns = new FlowLayoutPanel { AutoSize = true, FlowDirection = FlowDirection.RightToLeft, Dock = DockStyle.Fill, Margin = new Padding(0, 6, 0, 0) };
                var bCancel = new Button { Text = Lang.T("Cancel"), AutoSize = true, DialogResult = DialogResult.Cancel };
                var bOk = new Button { Text = Lang.T("Save"), AutoSize = true };
                var bOther = new Button { Text = Lang.T("Somewhere else…"), AutoSize = true, Margin = new Padding(3, 3, 24, 3) };
                btns.Controls.Add(bCancel); btns.Controls.Add(bOk); btns.Controls.Add(bOther);
                t.Controls.Add(btns); t.SetColumnSpan(btns, 2);
                f.Controls.Add(t);
                f.AcceptButton = bOk; f.CancelButton = bCancel;

                bOther.Click += (s, e) => { f.DialogResult = DialogResult.Cancel; BeginInvoke((Action)SaveList); };
                bOk.Click += (s, e) =>
                {
                    var name = CleanName(cb.Text);
                    if (name.Length == 0) { MessageBox.Show(f, Lang.T("Enter a name for the template."), f.Text); cb.Focus(); return; }
                    var path = TemplatePath(name);
                    if (File.Exists(path) && !name.Equals(currentTemplate, StringComparison.CurrentCultureIgnoreCase) &&
                        MessageBox.Show(f, Lang.T("There is already a template “") + name + Lang.T("”. Overwrite it?"), f.Text,
                            MessageBoxButtons.YesNo, MessageBoxIcon.Question) != DialogResult.Yes) return;
                    try
                    {
                        currentListConn = chkConn.Checked ? connText : null;
                        lock (tagsLock) TagIO.Save(path, tags, currentListConn);
                        SetCurrentList(path);
                        Notify(Lang.T("Template saved: ") + name + "  (" + Ui.Count(count, Lang.T("register"), Lang.T("registers")) + ")");
                        f.DialogResult = DialogResult.OK;
                    }
                    catch (Exception ex) { Notify(Lang.T("Cannot save the template “") + name + "”: " + ex.Message, Lv.Error); MessageBox.Show(f, ex.Message, Lang.T("Save error"), MessageBoxButtons.OK, MessageBoxIcon.Error); }
                };
                Ui.Fit(f, t);
                f.ShowDialog(this);
            }
        }
    }
}
