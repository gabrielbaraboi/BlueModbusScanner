using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Globalization;
using System.IO;
using System.Windows.Forms;

namespace ModbusScanner
{
    // Import / Export: harta registrelor pentru inginerii SCADA (formatul „Harta registri”, același ca în aplicația Xinje)
    // și tabelul cu valorile citite (pentru procese-verbale de probe).
    public partial class MainForm
    {
        void ShowImportExportMenu(Control anchor)
        {
            var m = new ContextMenuStrip();
            m.Items.Add(new ToolStripMenuItem("Lipește registre din Excel", null, (s, e) => { tabs.SelectedIndex = 0; PasteFromClipboard(); }) { ShortcutKeyDisplayString = "Ctrl+V" });
            m.Items.Add("Importă din fișier CSV / TXT…", null, (s, e) => ImportFileDialog());
            m.Items.Add(new ToolStripSeparator());
            m.Items.Add("Exportă harta registrelor pentru SCADA (Excel)…", null, (s, e) => ExportHarta());
            m.Items.Add("Exportă tabelul cu valorile citite (Excel)…", null, (s, e) => ExportValues());
            m.Items.Add(new ToolStripSeparator());
            m.Items.Add(new ToolStripMenuItem("Copiază tot tabelul (pentru Excel)", null, (s, e) => CopyAllTags()));
            m.Closed += (s, e) => BeginInvoke((Action)(() => m.Dispose()));
            m.Show(anchor, new Point(0, anchor.Height));
        }

        List<Tag> TagsForExport(bool onlyVisible)
        {
            if (onlyVisible) return VisibleTags();
            lock (tagsLock) return new List<Tag>(tags);
        }

        static string HartaType(Tag t)
        {
            if (AreaInfo.IsBit(t.Area)) return "BIT";
            switch (t.Type)
            {
                case DataType.Hex16: case DataType.Bin16: return "UINT16";
                default: return Codec.Name(t.Type);
            }
        }

        static string HartaKind(Area a)
        {
            switch (a)
            {
                case Area.Coil: return "Coil";
                case Area.DiscreteInput: return "Discrete";
                case Area.InputRegister: return "Input";
                default: return "Holding";
            }
        }

        static string ScaleNote(double scale, bool write)
        {
            if (scale == 1) return "";
            double inv = 1 / scale;
            bool divide = Math.Abs(inv - Math.Round(inv)) < 1e-9 && Math.Abs(inv) >= 2;
            var ci = CultureInfo.InvariantCulture;
            if (write) return divide ? "Se scrie valoarea x" + Math.Round(inv).ToString(ci) : "Se scrie valoarea / " + Codec.Fmt(scale);
            return divide ? "Trebuie impartit la " + Math.Round(inv).ToString(ci) : "Se inmulteste cu " + Codec.Fmt(scale);
        }

        static string OrderNote(Tag t)
        {
            if (AreaInfo.IsBit(t.Area)) return "";
            if (Codec.Is16(t.Type)) return t.Order == WordOrder.BADC || t.Order == WordOrder.DCBA ? "Octeti inversati (BA)" : "";
            return "Ordine " + Codec.OrderLabel(t.Type, t.Order);
        }

        static string Join(string a, string b) { return a.Length == 0 ? b : b.Length == 0 ? a : a + "; " + b; }

        // ---------- Harta registri ----------

        void ExportHarta()
        {
            int total; lock (tagsLock) total = tags.Count;
            if (total == 0) { Notify("Lista e goală – nu am ce exporta.", Lv.Warn, false); return; }
            using (var f = new AppForm { Text = "Exportă harta registrelor", FormBorderStyle = FormBorderStyle.FixedDialog, StartPosition = FormStartPosition.CenterParent, MinimizeBox = false, MaximizeBox = false, ShowInTaskbar = false, Font = new Font("Segoe UI", 9.5f), AutoScaleMode = AutoScaleMode.Dpi })
            {
                var t = Ui.Form2Col();
                var tbProj = new TextBox { Width = 260, Text = currentTemplate };
                Ui.Row(t, "Proiect / echipament:", tbProj);
                var chkWrite = new CheckBox { Text = "Pune holding registers și coils și la „Scriere”", AutoSize = true };
                var chkGroup = new CheckBox { Text = "Grupează pe slave ID (rând de secțiune „ID n”)", AutoSize = true };
                var chkVis = new CheckBox { Text = "Doar rândurile afișate acum (filtru)", AutoSize = true, Checked = FilterActive, Enabled = FilterActive };
                var chkOpen = new CheckBox { Text = "Deschide fișierul după export", AutoSize = true, Checked = true };
                var slaves = new List<byte>();
                lock (tagsLock) foreach (var x in tags) if (!slaves.Contains(x.Slave)) slaves.Add(x.Slave);
                chkGroup.Checked = slaves.Count > 1;
                foreach (var c in new Control[] { chkWrite, chkGroup, chkVis, chkOpen }) { t.Controls.Add(c); t.SetColumnSpan(c, 2); }
                var info = new Label
                {
                    AutoSize = true, ForeColor = Ui.Muted, MaximumSize = new Size(440, 0), Margin = new Padding(0, 6, 0, 0),
                    Text = "Același format ca exportul din aplicația Xinje: Nume parametru · Registru (0-based) · Tip registru · Tip data · Valori (unitatea) · Observații (scala, ordinea octeților). Coloanele ID_IO rămân goale pentru SCADA."
                };
                t.Controls.Add(info); t.SetColumnSpan(info, 2);
                var btns = new FlowLayoutPanel { FlowDirection = FlowDirection.RightToLeft, AutoSize = true, Anchor = AnchorStyles.Right, Margin = new Padding(0, 8, 0, 0) };
                var ok = new Button { Text = "Exportă…", AutoSize = true, DialogResult = DialogResult.OK };
                var no = new Button { Text = "Anulează", AutoSize = true, DialogResult = DialogResult.Cancel };
                btns.Controls.Add(no); btns.Controls.Add(ok);
                t.Controls.Add(btns); t.SetColumnSpan(btns, 2);
                f.Controls.Add(t); f.AcceptButton = ok; f.CancelButton = no;
                Ui.Fit(f, t);
                if (f.ShowDialog(this) != DialogResult.OK) return;

                var proj = tbProj.Text.Trim();
                using (var d = new SaveFileDialog { Filter = "Excel (*.xlsx)|*.xlsx", FileName = "Harta registri" + (proj.Length > 0 ? " " + CleanName(proj) : "") + ".xlsx" })
                {
                    if (d.ShowDialog(this) != DialogResult.OK) return;
                    try
                    {
                        int n = WriteHarta(d.FileName, proj, TagsForExport(chkVis.Checked), chkWrite.Checked, chkGroup.Checked);
                        Notify("Harta registrelor exportată: " + n + " rânduri → " + Path.GetFileName(d.FileName));
                        if (chkOpen.Checked) OpenFile(d.FileName);
                    }
                    catch (Exception ex) { Notify("Exportul a eșuat: " + ex.Message, Lv.Error); MessageBox.Show(this, ex.Message, "Eroare la export", MessageBoxButtons.OK, MessageBoxIcon.Error); }
                }
            }
        }

        int WriteHarta(string path, string project, List<Tag> list, bool writable, bool group)
        {
            var x = new XlsxSheet();
            int R = 1;
            for (int c = 1; c <= 15; c++) x.Cell(R, c, "", XlsxSheet.SHead);
            x.Cell(R, 3, "Citire", XlsxSheet.SHead); x.Merge("C1:F1");
            x.Cell(R, 10, "Scriere", XlsxSheet.SHead); x.Merge("J1:M1");
            R++;
            string[] head = { "Nume parametru", "ID_IO", "Registru", "Tip registru", "Tip data", "Valori", "Observatii", "", "ID_IO", "Registru", "Tip registru", "Tip data", "Valori", "Observatii", "" };
            for (int c = 1; c <= 15; c++) x.Cell(R, c, head[c - 1], XlsxSheet.SHead);
            R++;

            var order = new List<byte>();
            foreach (var t in list) if (!order.Contains(t.Slave)) order.Add(t.Slave);
            if (!group) order = new List<byte> { 0 };
            int written = 0;
            foreach (var sl in order)
            {
                if (group)
                {
                    x.Cell(R, 1, "", XlsxSheet.SSecLeft);
                    for (int c = 2; c <= 13; c++) x.Cell(R, c, "", XlsxSheet.SSec);
                    x.Cell(R, 14, "", XlsxSheet.SSecRight);
                    x.Cell(R, 15, "", XlsxSheet.SSpacer);
                    x.Cell(R, 5, "ID " + sl, XlsxSheet.SSec);
                    R++;
                }
                foreach (var t in list)
                {
                    if (group && t.Slave != sl) continue;
                    bool bit = AreaInfo.IsBit(t.Area);
                    string values = t.Unit.Length > 0 ? t.Unit : bit ? "0=NU, 1=DA" : "";
                    x.Cell(R, 1, t.DisplayName, XlsxSheet.SData);
                    x.Cell(R, 2, "", XlsxSheet.SData);
                    x.Num(R, 3, t.Address, XlsxSheet.SData);
                    x.Cell(R, 4, HartaKind(t.Area), XlsxSheet.SData);
                    x.Cell(R, 5, HartaType(t), XlsxSheet.SData);
                    x.Cell(R, 6, values, XlsxSheet.SData);
                    x.Cell(R, 7, Join(bit ? "" : (Scaling.Describe(t) ?? ScaleNote(t.Scale, false)), OrderNote(t)), XlsxSheet.SData);
                    x.Cell(R, 8, "", XlsxSheet.SSpacer);
                    x.Cell(R, 9, "", XlsxSheet.SData);
                    if (writable && AreaInfo.Writable(t.Area))
                    {
                        x.Num(R, 10, t.Address, XlsxSheet.SData);
                        x.Cell(R, 11, HartaKind(t.Area), XlsxSheet.SData);
                        x.Cell(R, 12, HartaType(t), XlsxSheet.SData);
                        x.Cell(R, 13, values, XlsxSheet.SData);
                        x.Cell(R, 14, Join(bit ? "" : (Scaling.Describe(t) ?? ScaleNote(t.Scale, true)), OrderNote(t)), XlsxSheet.SData);
                    }
                    else for (int c = 10; c <= 14; c++) x.Cell(R, c, "", XlsxSheet.SData);
                    x.Cell(R, 15, "", XlsxSheet.SSpacer);
                    R++; written++;
                }
            }
            string sheet = "Harta registri" + (project.Length > 0 ? " " + project : "");
            foreach (var ch in new[] { '\\', '/', '?', '*', '[', ']', ':' }) sheet = sheet.Replace(ch, '-');
            if (sheet.Length > 31) sheet = sheet.Substring(0, 31);
            x.Save(path, sheet, new[] { 51.6, 6.8, 9.0, 8.8, 8.4, 22.1, 38.8, 2.5, 6.8, 9.0, 8.8, 8.4, 31.0, 36.0, 2.6 }, "A3");
            return written;
        }

        // ---------- tabelul cu valori (raport) ----------

        void ExportValues()
        {
            int total; lock (tagsLock) total = tags.Count;
            if (total == 0) { Notify("Lista e goală – nu am ce exporta.", Lv.Warn, false); return; }
            var list = TagsForExport(FilterActive);
            using (var d = new SaveFileDialog { Filter = "Excel (*.xlsx)|*.xlsx", FileName = "Citire " + (currentTemplate.Length > 0 ? CleanName(currentTemplate) + " " : "") + DateTime.Now.ToString("yyyy-MM-dd HHmm") + ".xlsx" })
            {
                if (d.ShowDialog(this) != DialogResult.OK) return;
                try
                {
                    WriteValues(d.FileName, list);
                    Notify("Tabel exportat: " + list.Count + " rânduri → " + Path.GetFileName(d.FileName));
                    OpenFile(d.FileName);
                }
                catch (Exception ex) { Notify("Exportul a eșuat: " + ex.Message, Lv.Error); MessageBox.Show(this, ex.Message, "Eroare la export", MessageBoxButtons.OK, MessageBoxIcon.Error); }
            }
        }

        void WriteValues(string path, List<Tag> list)
        {
                    var x = new XlsxSheet();
                    var model = Plc.Get(AddrSync.PlcIndex);
                    string title = "Citire " + DateTime.Now.ToString("dd.MM.yyyy HH:mm:ss") + (connDescription.Length > 0 ? "  –  " + connDescription : "")
                        + (currentTemplate.Length > 0 ? "  –  " + currentTemplate : "") + (FilterActive ? "  –  filtru: " + tbFilter.Text.Trim() : "");
                    x.Cell(1, 1, title, XlsxSheet.STitle);
                    var head = new List<string> { "Nume", "Slave", "Zonă", "Adresă", "Modicon" };
                    if (model != null) head.Add("Adresă PLC (" + model.Short + ")");
                    head.AddRange(new[] { "Tip", "Ordine", "Scală", "Valoare", "Unitate", "Min", "Max", "Brut (hex)", "Ora", "Stare" });
                    for (int c = 0; c < head.Count; c++) x.Cell(2, c + 1, head[c], XlsxSheet.SHead);
                    int R = 3;
                    foreach (var t in list)
                    {
                        int c = 1;
                        x.Cell(R, c++, t.DisplayName, XlsxSheet.SLeft);
                        x.Num(R, c++, t.Slave, XlsxSheet.SData);
                        x.Cell(R, c++, AreaInfo.Short(t.Area), XlsxSheet.SData);
                        x.Num(R, c++, t.Address, XlsxSheet.SData);
                        x.Cell(R, c++, Ui.Modicon(t.Area, t.Address), XlsxSheet.SData);
                        if (model != null) x.Cell(R, c++, Plc.Label(model, t.Area, t.Address), XlsxSheet.SData);
                        x.Cell(R, c++, Codec.Name(t.Type), XlsxSheet.SData);
                        x.Cell(R, c++, Codec.OrderLabel(t.Type, t.Order), XlsxSheet.SData);
                        if (AreaInfo.IsBit(t.Area)) x.Cell(R, c++, "", XlsxSheet.SData); else x.NumD(R, c++, t.Scale, XlsxSheet.SData);
                        bool num = t.HasValue && !t.Error && t.Type != DataType.Hex16 && t.Type != DataType.Bin16 && !double.IsNaN(t.Value);
                        if (num) x.NumD(R, c++, Clean(t.Value, t), XlsxSheet.SData); else x.Cell(R, c++, t.HasValue && !t.Error ? DisplayValue(t) : "", XlsxSheet.SData);
                        x.Cell(R, c++, t.Unit, XlsxSheet.SData);
                        if (double.IsNaN(t.Min)) x.Cell(R, c++, "", XlsxSheet.SData); else x.NumD(R, c++, Clean(t.Min, t), XlsxSheet.SData);
                        if (double.IsNaN(t.Max)) x.Cell(R, c++, "", XlsxSheet.SData); else x.NumD(R, c++, Clean(t.Max, t), XlsxSheet.SData);
                        x.Cell(R, c++, t.RawText, XlsxSheet.SData);
                        x.Cell(R, c++, t.HasValue ? t.Time.ToString("HH:mm:ss") : "", XlsxSheet.SData);
                        x.Cell(R, c++, t.Paused ? "pauză" : t.Status, XlsxSheet.SLeft);
                        R++;
                    }
                    var widths = new List<double> { 34, 6.5, 9, 8, 9 };
                    if (model != null) widths.Add(12);
                    widths.AddRange(new double[] { 9, 10, 7, 13, 8, 11, 11, 14, 9, 30 });
                    x.Save(path, "Citire", widths.ToArray(), "A3");
        }

        // FLOAT32 la precizia lui (230.4, nu 230.399994)
        static double Clean(double v, Tag t)
        {
            double d;
            if (double.TryParse(Codec.FmtValue(v, t.Type, t.Scale), NumberStyles.Float, CultureInfo.InvariantCulture, out d)) return d;
            return Math.Round(v, 6);
        }

        void OpenFile(string path)
        {
            try { Process.Start(path); } catch { }
        }
    }
}
