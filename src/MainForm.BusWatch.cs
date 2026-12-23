using System;
using System.Collections.Generic;
using System.Drawing;
using System.Globalization;
using System.Text;
using System.Windows.Forms;

namespace ModbusScanner
{
    // 1.21: the “Line summary” window of the Terminal (logic in BusWatch.cs)
    public partial class MainForm
    {
        readonly BusWatch busWatch = new BusWatch(); BusWatchForm busForm;

        internal void ShowBusWatch()
        {
            if (busForm != null && !busForm.IsDisposed) { busForm.Activate(); return; }
            busForm = new BusWatchForm(this); busForm.Show(this);
        }

        internal class BusWatchForm : AppForm
        {
            readonly MainForm main; internal readonly ListView list; internal readonly Label lVerdict; readonly Label lInfo; readonly Timer timer;

            public BusWatchForm(MainForm main)
            {
                this.main = main;
                Text = Lang.T("Line summary – Terminal"); Font = new Font("Segoe UI", 9.5f); AutoScaleMode = AutoScaleMode.Dpi;
                StartPosition = FormStartPosition.CenterParent; ShowInTaskbar = false; MinimizeBox = false;
                Size = new Size(1080, 400); MinimumSize = new Size(620, 260);
                var t = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 4, Padding = new Padding(10) };
                t.RowStyles.Add(new RowStyle(SizeType.AutoSize)); t.RowStyles.Add(new RowStyle(SizeType.AutoSize)); t.RowStyles.Add(new RowStyle(SizeType.Percent, 100)); t.RowStyles.Add(new RowStyle(SizeType.AutoSize));
                lVerdict = new Label { AutoSize = true, Font = new Font("Segoe UI", 11f, FontStyle.Bold), Margin = new Padding(0, 0, 0, 2) };
                lInfo = new Label { AutoSize = true, ForeColor = Ui.Muted, Margin = new Padding(1, 0, 0, 8) };
                t.Controls.Add(lVerdict, 0, 0); t.Controls.Add(lInfo, 0, 1);
                list = new ListView { Dock = DockStyle.Fill, View = View.Details, FullRowSelect = true, GridLines = true, HideSelection = false, ShowItemToolTips = true };
                list.Columns.Add("ID", 46);
                foreach (var c in new[] { Lang.T("Requests"), Lang.T("Answers"), Lang.T("No answer"), Lang.T("Exceptions"), Lang.T("Average ms"), Lang.T("Maximum ms") }) list.Columns.Add(c, 92, HorizontalAlignment.Right);
                list.Columns.Add(Lang.T("Last seen"), 86); list.Columns.Add(Lang.T("What the master asks for"), 330);
                t.Controls.Add(list, 0, 2);
                var bar = new FlowLayoutPanel { AutoSize = true, Dock = DockStyle.Fill, WrapContents = false, Margin = new Padding(0, 8, 0, 0) };
                var bReset = new Button { Text = Lang.T("Reset"), AutoSize = true }; bReset.Click += (s, e) => { main.busWatch.Reset(); Fill(); };
                var bCopy = new Button { Text = Lang.T("Copy"), AutoSize = true }; bCopy.Click += (s, e) => { try { Clipboard.SetText(AsText()); } catch { } };
                var bClose = new Button { Text = Lang.T("Close"), AutoSize = true, Margin = new Padding(16, 3, 3, 3) }; bClose.Click += (s, e) => Close(); CancelButton = bClose;
                bar.Controls.Add(bReset); bar.Controls.Add(bCopy); bar.Controls.Add(bClose);
                bar.Controls.Add(new Label { AutoSize = true, ForeColor = Ui.Muted, Margin = new Padding(14, 9, 0, 0), Text = Lang.T("Times are approximate: USB adapters deliver the bytes in groups.") });
                t.Controls.Add(bar, 0, 3); Controls.Add(t);
                timer = new Timer { Interval = 1000 }; timer.Tick += (s, e) => Fill();
                Load += (s, e) => { Fill(); timer.Start(); }; FormClosed += (s, e) => timer.Dispose();
            }

            internal void Fill()
            {
                var w = main.busWatch; w.Tick(DateTime.Now); int lv;
                bool decOff = !((Item<FrameProto?>)main.cbTDecode.SelectedItem).Value.HasValue;
                if (main.termLink == null && w.Good + w.Bad == 0) { lv = 0; lVerdict.Text = Lang.T("Connect the Terminal to the line you want to listen to."); }
                else if (decOff) { lv = 2; lVerdict.Text = Lang.T("Turn on “Modbus decoding” in the Terminal."); }
                else lVerdict.Text = w.Verdict(out lv);
                lVerdict.ForeColor = lv == 1 ? Ui.Ok : lv == 2 ? Ui.Warn : lv == 3 ? Ui.Err : SystemColors.ControlText;
                lInfo.Text = Lang.T("Since ##line") + w.Started.ToString("HH:mm:ss") + "  ·  " + w.Good + Lang.T(" good frames") + "  ·  " + w.Bad + Lang.T(" damaged packets") + "  ·  " + Lang.T("listens only, sends nothing");
                var units = w.Units;
                list.BeginUpdate();
                while (list.Items.Count > units.Count) list.Items.RemoveAt(list.Items.Count - 1);
                for (int i = 0; i < units.Count; i++)
                {
                    var c = Cells(units[i]);
                    if (i == list.Items.Count) { var n = new ListViewItem(c); list.Items.Add(n); }
                    var it = list.Items[i];
                    for (int k = 0; k < c.Length; k++) if (it.SubItems[k].Text != c[k]) it.SubItems[k].Text = c[k];
                    var u = units[i];
                    it.ForeColor = u.NoResponse > 0 && u.Ok + u.Exceptions == 0 ? Ui.Err : u.Exceptions > 0 || u.NoResponse * 50 >= u.Requests && u.NoResponse > 1 ? Ui.Warn : list.ForeColor;
                    it.ToolTipText = Blocks(u, 30, "\n");
                }
                list.EndUpdate();
            }

            static string[] Cells(BusWatch.Unit u)
            {
                return new[] { u.Id == 0 ? "0 (broadcast)" : u.Id.ToString(), u.Requests.ToString(), u.Ok.ToString(), u.NoResponse.ToString(), u.Exceptions + (u.LastException > 0 ? " (" + u.LastException.ToString("X2") + ")" : ""),
                    u.Timed > 0 ? u.AvgMs.ToString("0") : "—", u.Timed > 0 ? u.MaxMs.ToString("0") : "—", u.Last.ToString("HH:mm:ss"), Blocks(u, 6, ",  ") };
            }

            static string Blocks(BusWatch.Unit u, int max, string sep)
            {
                var l = new List<string>(); foreach (var b in u.Blocks) { if (l.Count == max) { l.Add("… +" + (u.Blocks.Count - max)); break; } l.Add(BusWatch.BlockText(b)); }
                return string.Join(sep, l.ToArray());
            }

            internal string AsText()
            {
                var sb = new StringBuilder(); sb.AppendLine(lVerdict.Text).AppendLine(lInfo.Text);
                var h = new List<string>(); foreach (ColumnHeader c in list.Columns) h.Add(c.Text); sb.AppendLine(string.Join("\t", h.ToArray()));
                foreach (var u in main.busWatch.Units) sb.AppendLine(string.Join("\t", Cells(u)));
                return sb.ToString();
            }
        }
    }
}
