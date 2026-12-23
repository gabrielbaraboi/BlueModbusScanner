using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Text;
using System.Threading;
using System.Windows.Forms;

namespace ModbusScanner
{
    // 1.21: the “Device library” window (files and network in DeviceLib.cs)
    public partial class MainForm
    {
        Button btnDevLib;

        internal void ShowDeviceLibrary() { using (var f = new DeviceLibForm(this)) f.ShowDialog(this); }

        // same as an import: one Undo step, the new rows selected
        internal void AddFromLibrary(DeviceInfo d, byte slave)
        {
            var l = DeviceLib.Registers(d, slave, d.Model + " · ID " + slave);
            if (l.Count == 0) return;
            PushUndo(Lang.T("Add ") + d.Title);
            lock (tagsLock) tags.AddRange(l);
            RebuildKeepSelection(l); ScrollToLastVisible(); SyncChartSeries();
            Notify(d.Title + ", ID " + slave + ": " + l.Count + (l.Count == 1 ? Lang.T(" register added") : Lang.T(" registers added")) + Lang.T("  (Ctrl+Z = undo)"));
        }

        internal class DeviceLibForm : AppForm
        {
            readonly MainForm main; internal readonly ListView list, regs; internal readonly TextBox tbFind; internal readonly NumericUpDown nId; internal readonly Button bAdd, bRefresh, bShare; internal readonly Label lInfo; readonly LinkLabel lnk;
            List<DeviceInfo> all = new List<DeviceInfo>(); internal bool Busy;

            public DeviceLibForm(MainForm main)
            {
                this.main = main;
                Text = Lang.T("Device library"); Font = new Font("Segoe UI", 9.5f); AutoScaleMode = AutoScaleMode.Dpi;
                StartPosition = FormStartPosition.CenterParent; ShowInTaskbar = false; MinimizeBox = false; Size = new Size(1040, 560); MinimumSize = new Size(760, 380);
                var t = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 2, RowCount = 4, Padding = new Padding(10) };
                t.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 52)); t.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 48));
                t.RowStyles.Add(new RowStyle(SizeType.AutoSize)); t.RowStyles.Add(new RowStyle(SizeType.Percent, 100)); t.RowStyles.Add(new RowStyle(SizeType.AutoSize)); t.RowStyles.Add(new RowStyle(SizeType.AutoSize));
                var top = new FlowLayoutPanel { AutoSize = true, Dock = DockStyle.Fill, WrapContents = false, Margin = new Padding(0, 0, 0, 6) };
                top.Controls.Add(new Label { Text = Lang.T("Search:"), AutoSize = true, Margin = new Padding(0, 6, 4, 0) });
                tbFind = new TextBox { Width = 220 }; tbFind.TextChanged += (s, e) => Fill(); top.Controls.Add(tbFind);
                bRefresh = new Button { Text = Lang.T("Refresh"), AutoSize = true, Margin = new Padding(10, 1, 3, 0) }; bRefresh.Click += (s, e) => Refresh(true); top.Controls.Add(bRefresh);
                t.Controls.Add(top, 0, 0); t.SetColumnSpan(top, 2);
                list = NewList(); foreach (var c in new[] { Lang.T("Vendor"), Lang.T("Model"), Lang.T("Factory settings") }) list.Columns.Add(c, c == Lang.T("Model") ? 196 : 112); list.Columns.Add(Lang.T("Registers"), 70, HorizontalAlignment.Right);
                list.SelectedIndexChanged += (s, e) => ShowSelected(); list.DoubleClick += (s, e) => Add();
                regs = NewList(); regs.Columns.Add(Lang.T("Name"), 190); regs.Columns.Add(Lang.T("Address"), 70, HorizontalAlignment.Right); regs.Columns.Add("Modicon", 70, HorizontalAlignment.Right); regs.Columns.Add(Lang.T("Type"), 76); regs.Columns.Add(Lang.T("Unit"), 52);
                t.Controls.Add(list, 0, 1); t.Controls.Add(regs, 1, 1);
                var bar = new FlowLayoutPanel { AutoSize = true, Dock = DockStyle.Fill, WrapContents = false, Margin = new Padding(0, 8, 0, 0) };
                bar.Controls.Add(new Label { Text = "Slave ID:", AutoSize = true, Margin = new Padding(0, 8, 4, 0) });
                nId = new NumericUpDown { Minimum = 1, Maximum = 247, Value = 1, Width = 60, Margin = new Padding(0, 4, 8, 0) }; bar.Controls.Add(nId);
                bAdd = new Button { Text = Lang.T("Add to the list"), AutoSize = true, Enabled = false }; bAdd.Click += (s, e) => Add(); bar.Controls.Add(bAdd);
                bShare = new Button { Text = Lang.T("Share a device…"), AutoSize = true, Margin = new Padding(16, 3, 3, 3) }; bShare.Click += (s, e) => Share(); bar.Controls.Add(bShare);
                var bClose = new Button { Text = Lang.T("Close"), AutoSize = true }; bClose.Click += (s, e) => Close(); CancelButton = bClose; bar.Controls.Add(bClose);
                lnk = new LinkLabel { Text = Lang.T("The register list it was made from"), AutoSize = true, Margin = new Padding(14, 9, 0, 0), Visible = false }; lnk.LinkClicked += (s, e) => { var d = Selected; if (d != null && d.Source.Length > 0) Web(d.Source); }; bar.Controls.Add(lnk);
                t.Controls.Add(bar, 0, 2); t.SetColumnSpan(bar, 2);
                lInfo = new Label { AutoSize = true, ForeColor = Ui.Muted, Margin = new Padding(0, 8, 0, 0) }; t.Controls.Add(lInfo, 0, 3); t.SetColumnSpan(lInfo, 2);
                Controls.Add(t); Theme.MarkPrimary(bAdd, Theme.Go);
                new ToolTip().SetToolTip(bShare, Lang.T("Makes a library file from the rows selected in Read / write (or from the whole list), without the connection."));
                Load += (s, e) => { all = DeviceLib.Local(); Fill(); Refresh(false); };
            }

            static ListView NewList() { return new ListView { Dock = DockStyle.Fill, View = View.Details, FullRowSelect = true, GridLines = true, HideSelection = false, MultiSelect = false }; }
            void Info(string s, Color c) { lInfo.Text = s; lInfo.ForeColor = c; }
            void Web(string url) { try { Process.Start(url); } catch (Exception ex) { Info(ex.Message, Ui.Err); } }
            DeviceInfo Selected { get { return list.SelectedItems.Count > 0 ? (DeviceInfo)list.SelectedItems[0].Tag : null; } }

            void Refresh(bool asked)
            {
                if (Busy) return;
                Busy = true; bRefresh.Enabled = false; Info(Lang.T("Looking for new devices on GitHub…"), Ui.Muted);
                ThreadPool.QueueUserWorkItem(x =>
                {
                    int failed = 0; string err = null; try { failed = DeviceLib.Sync(); } catch (Exception ex) { err = Updater.Explain(ex); }
                    var now = DeviceLib.Local();
                    try
                    {
                        BeginInvoke((Action)(() =>
                        {
                            Busy = false; bRefresh.Enabled = true; all = now; Fill();
                            string n = Ui.Count(all.Count, Lang.T("device"), Lang.T("devices")) + Lang.T(" on this PC, also without internet");
                            if (err != null) Info(all.Count > 0 ? n + Lang.T(". The list was not refreshed: ") + err + "." : Lang.T("The library cannot be downloaded: ") + err + ".", all.Count > 0 && !asked ? Ui.Muted : Ui.Warn);
                            else if (failed > 0) Info(n + ". " + Lang.T("Files that could not be downloaded: ") + failed + ".", Ui.Warn);
                            else Info(n + ".", Ui.Muted);
                        }));
                    }
                    catch { }   // the window closed meanwhile
                });
            }

            void Fill()
            {
                var keep = Selected != null ? Selected.File.Name : null; var words = tbFind.Text.Trim().ToLowerInvariant().Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries);
                list.BeginUpdate(); list.Items.Clear();
                foreach (var d in all)
                {
                    var hay = d.Title.ToLowerInvariant(); bool ok = true; foreach (var w in words) if (hay.IndexOf(w, StringComparison.Ordinal) < 0) ok = false;
                    if (!ok) continue;
                    var it = new ListViewItem(new[] { d.Vendor, d.Model, d.Settings, d.Registers.ToString() }) { Tag = d }; list.Items.Add(it);
                    if (d.File.Name == keep) it.Selected = true;
                }
                if (list.SelectedItems.Count == 0 && list.Items.Count > 0) list.Items[0].Selected = true;
                list.EndUpdate(); ShowSelected();
            }

            void ShowSelected()
            {
                var d = Selected; bAdd.Enabled = d != null; lnk.Visible = d != null && d.Source.Length > 0;
                regs.BeginUpdate(); regs.Items.Clear();
                if (d != null) try { foreach (var r in DeviceLib.Registers(d, 1, "")) regs.Items.Add(new ListViewItem(new[] { r.Name, r.Address.ToString(), Ui.Modicon(r.Area, r.Address), Codec.Name(r.Type), r.Unit })); } catch (Exception ex) { Info(ex.Message, Ui.Err); }
                regs.EndUpdate();
            }

            internal void Add()
            {
                var d = Selected; if (d == null) return;
                try { main.AddFromLibrary(d, (byte)nId.Value); Info(d.Title + ", ID " + nId.Value + Lang.T(": added to Read / write."), Ui.Ok); if (nId.Value < nId.Maximum) nId.Value++; }
                catch (Exception ex) { Info(ex.Message, Ui.Err); }
            }

            void Share()
            {
                var sel = main.SelectedTags(); List<Tag> l;
                if (sel.Count > 1) l = sel; else lock (main.tagsLock) l = new List<Tag>(main.tags);
                if (l.Count == 0) { Info(Lang.T("The list is empty: first add the device's registers in Read / write."), Ui.Warn); return; }
                Func<string, string> need = s => s.Trim().Length == 0 ? Lang.T("Fill it in.") : null; var title = Lang.T("Share a device") + " – " + Ui.Count(l.Count, Lang.T("register"), Lang.T("registers"));
                var vendor = Ui.Prompt(this, title, Lang.T("Vendor (e.g. Eastron):"), "", need); if (vendor == null) return;
                var model = Ui.Prompt(this, title, Lang.T("Model (e.g. SDM630):"), "", need); if (model == null) return;
                var set = Ui.Prompt(this, title, Lang.T("Factory settings, optional (e.g. 9600 8N1):"), ""); if (set == null) return;
                var src = Ui.Prompt(this, title, Lang.T("Web address of the manual, optional:"), ""); if (src == null) return;
                using (var d = new SaveFileDialog { Filter = Lang.T("Register list (*.mbl)|*.mbl"), FileName = DeviceLib.FileName(vendor, model) })
                {
                    if (d.ShowDialog(this) != DialogResult.OK) return;
                    try { SafeFile.WriteAllText(d.FileName, DeviceLib.Export(l, vendor, model, set, src), new UTF8Encoding(true)); } catch (Exception ex) { Info(ex.Message, Ui.Err); return; }
                    int a = Ui.Ask(this, Lang.T("Share a device"), Lang.T("The file is ready."), Lang.T("The library is public: check that the register names contain no client or site names. Then upload the file on the GitHub page (you need an account)."), 0, Lang.T("Open the GitHub page"), Lang.T("Close"));
                    if (a == 0) Web(DeviceLib.UploadPage);
                }
            }
        }
    }
}
