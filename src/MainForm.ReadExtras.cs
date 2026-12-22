using System;
using System.Collections.Generic;
using System.Drawing;
using System.Globalization;
using System.IO;
using System.Text;
using System.Threading;
using System.Windows.Forms;

namespace ModbusScanner
{
    // Read / write: filter, read once, pause per row, status bar, connection state, window title,
    // tooltip with the bits of the value, files dropped on the window.
    public partial class MainForm
    {
        TextBox tbFilter;
        CheckBox chkOnlyErr, chkSkipDead;
        Button btnReadOnce;
        System.Windows.Forms.Timer filterTimer;
        int filterTick;

        // ---------- filter ----------

        bool FilterActive { get { return (snap != null && snapOnlyChanged) || (tbFilter != null && tbFilter.Text.Trim().Length > 0) || (chkOnlyErr != null && chkOnlyErr.Checked); } }

        // without diacritics, lower case
        static string Norm(string s)
        {
            var d = (s ?? "").Normalize(NormalizationForm.FormD);
            var sb = new StringBuilder(d.Length);
            foreach (var ch in d)
                if (CharUnicodeInfo.GetUnicodeCategory(ch) != UnicodeCategory.NonSpacingMark) sb.Append(ch);
            return sb.ToString().ToLowerInvariant();
        }

        string Haystack(Tag t)
        {
            var plc = Plc.Label(Plc.Get(AddrSync.PlcIndex), t.Area, t.Address);
            return Norm(t.DisplayName + " | id" + t.Slave + " @" + t.Slave + " | " + AreaInfo.Short(t.Area) + " | " + t.Address + " | " + Ui.Modicon(t.Area, t.Address)
                + " | 0x" + t.Address.ToString("X4") + " | " + Codec.Name(t.Type) + " | " + t.Unit + " | " + plc + " | " + (t.Paused ? Lang.T("paused") : t.Status) + (t.Group.Length > 0 ? " | " + t.Group : "") + (Limits.State(t) != 0 ? Lang.T(" | limits ") + Limits.StateText(t) : ""));
        }

        bool Matches(Tag t, string[] words)
        {
            if (chkOnlyErr.Checked && !(t.Error && !t.Paused)) return false;
            if (snap != null && snapOnlyChanged && !SnapChanged(t)) return false;
            if (words.Length == 0) return true;
            var h = Haystack(t);
            foreach (var w in words)
            {
                int id;
                // “id:3” = exactly slave ID 3 (not 30…39)
                if (w.StartsWith("id:") && int.TryParse(w.Substring(3), out id)) { if (t.Slave != id) return false; continue; }
                if (h.IndexOf(w, StringComparison.Ordinal) < 0) return false;
            }
            return true;
        }

        void ApplyFilter()
        {
            if (grid == null || tbFilter == null) return;
            var words = Norm(tbFilter.Text).Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries);
            bool any = FilterActive;
            // the current row cannot be hidden: move it first
            var cur = grid.CurrentRow;
            var ct = cur != null ? cur.Tag as Tag : null;
            if (cur != null && (ct != null ? (any && !Matches(ct, words)) || (!any && IsCollapsed(GroupKey(ct))) : any)) { try { grid.CurrentCell = null; } catch { } }
            fillingGrid = true;
            try
            {
                foreach (DataGridViewRow r in grid.Rows)
                {
                    var t = r.Tag as Tag;
                    var gh = r.Tag as GroupHead;
                    // with a filter all matches are visible, also in collapsed groups; a group header stays if it has something to show
                    bool vis = gh != null ? !any || gh.Tags.Exists(x => Matches(x, words)) : any ? t != null && Matches(t, words) : t == null || !IsCollapsed(GroupKey(t));
                    if (r.Visible != vis)
                    {
                        if (!vis && r.Selected) r.Selected = false;
                        try { r.Visible = vis; } catch { }
                    }
                }
            }
            finally { fillingGrid = false; }
            tbFilter.BackColor = tbFilter.Text.Trim().Length > 0 ? Color.FromArgb(255, 250, 225) : SystemColors.Window;
            UpdateBottomLine();
        }

        List<Tag> VisibleTags()
        {
            var l = new List<Tag>();
            // rows in collapsed groups count as displayed: only the filter removes them
            var words = Norm(tbFilter.Text).Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries);
            foreach (DataGridViewRow r in grid.Rows) { var t = r.Tag as Tag; if (t != null && (!FilterActive || Matches(t, words))) l.Add(t); }
            return l;
        }

        void ScrollToLastVisible()
        {
            for (int i = grid.Rows.Count - 1; i >= 0; i--)
                if (grid.Rows[i].Visible) { try { grid.FirstDisplayedScrollingRowIndex = i; } catch { } return; }
        }

        // ---------- status bar ----------

        void UpdateBottomLine()
        {
            if (lblCycle == null) return;
            var parts = new List<string>();
            if (poller.Running) parts.Add(Lang.T("Cycle: ") + lastCycleMs + " ms  •  " + poller.Cycles + Lang.T(" cycles"));
            else if (Connected) parts.Add(Lang.T("Stopped"));
            string dead = poller.SkipDead && poller.Busy ? poller.DeadText() : "";
            if (dead.Length > 0) parts.Add("⚠ " + dead);
            if (FilterActive)
            {
                int vis = 0, all = 0;
                foreach (DataGridViewRow r in grid.Rows) if (r.Tag is ModbusScanner.Tag) { all++; if (r.Visible) vis++; }
                parts.Add(Lang.T("Filter: ") + vis + Lang.T(" of ##count") + all + Lang.T(" rows"));
            }
            int paused = 0;
            lock (tagsLock) foreach (var t in tags) if (t.Paused) paused++;
            if (snap != null) parts.Add(SnapChangedCount() + Lang.T(" changed since ") + snapTime.ToString("HH:mm:ss"));
            if (limitsOut > 0) parts.Add("⚠ " + limitsOut + Lang.T(" outside the limits"));
            if (paused > 0) parts.Add("⏸ " + paused + Lang.T(" paused"));
            var text = string.Join("  •  ", parts.ToArray());
            if (lblCycle.Text != text) lblCycle.Text = text;
            var c = dead.Length > 0 ? Color.FromArgb(176, 82, 0) : Ui.Muted;
            if (lblCycle.ForeColor != c) lblCycle.ForeColor = c;
            // “errors only”: rows enter / leave the list as errors appear / disappear
            if (chkOnlyErr != null && (chkOnlyErr.Checked || (snap != null && snapOnlyChanged)) && ++filterTick % 4 == 0 && !grid.IsCurrentCellInEditMode) ApplyFilter();
        }

        // ---------- the connection: lost / restored ----------

        string connDescription = "";

        void UpdateTitle()
        {
            var t = AboutForm.AppName + " " + AboutForm.VersionText;
            if (Program.Window > 1) t += Lang.T("  (window ") + Program.Window + ")";
            if (currentTemplate.Length > 0) t += "  —  " + currentTemplate + (ListDirty ? " *" : "");
            if (Connected && connDescription.Length > 0) t += "  —  " + connDescription;
            if (ReadOnlyMode) t += Lang.T("  —  READ ONLY");
            if (Text != t) Text = t;
        }

        // ---------- read once / now ----------

        void ReadOnce()
        {
            if (!Connected) { Notify(Lang.T("Connect first (the Connection bar above)."), Lv.Warn, false); return; }
            int n; lock (tagsLock) n = tags.Count;
            if (n == 0) { Notify(Lang.T("The list is empty – add registers."), Lv.Warn, false); return; }
            poller.IntervalMs = (int)nInterval.Value;
            poller.Group = chkGroup.Checked; poller.MaxRegs = (int)nMaxRegs.Value; poller.MaxGap = (int)nGapRegs.Value;
            poller.SkipDead = chkSkipDead.Checked;
            if (poller.ReadOnce()) Notify(poller.Running ? Lang.T("A new cycle was started now.") : Lang.T("Reading the list once…"), Lv.Info, false);
        }

        void ReadSelectedNow()
        {
            var c = client;
            var sel = SelectedTags();
            if (c == null || sel.Count == 0) return;
            ThreadPool.QueueUserWorkItem(_ =>
            {
                try { poller.ReadTagsNow(sel); } catch { }
            });
            Notify(Lang.T("Reading ") + sel.Count + (sel.Count == 1 ? Lang.T(" row") : Lang.T(" rows")) + "…", Lv.Info, false);
        }

        void SetPaused(bool on)
        {
            var sel = SelectedTags();
            if (sel.Count == 0) return;
            PushUndo(on ? Lang.T("Pause on ") + sel.Count + Lang.T(" rows") : Lang.T("Resume reading on ") + sel.Count + Lang.T(" rows"));
            foreach (var t in sel) t.Paused = on;
            RebuildKeepSelection(sel);
            Notify(on ? sel.Count + Lang.T(" rows paused – no longer read (Resume reading in the same menu)") : Lang.T("Reading was resumed for ") + sel.Count + Lang.T(" rows"));
        }

        // ---------- value tooltip: bits, hex, request duration ----------

        static string ValueTip(Tag t)
        {
            if (t.Raw == null || t.Raw.Length == 0)
                return t.HasValue && AreaInfo.IsBit(t.Area) ? (t.Value != 0 ? "ON (1)" : "OFF (0)") + (t.RespMs >= 0 ? Lang.T("  ·  response in ") + t.RespMs + " ms" : "") : "";
            var sb = new StringBuilder();
            if (t.Raw.Length <= 2)
            {
                // bits in the order of the registers read; for 16 bits: 15…0
                var on = new List<string>();
                for (int w = 0; w < t.Raw.Length; w++)
                {
                    var bits = Convert.ToString(t.Raw[w], 2).PadLeft(16, '0');
                    sb.Append(t.Raw.Length > 1 ? "Reg " + (t.Address + w) + Lang.T("  bits 15…0:  ") : Lang.T("Bits 15…0:  "))
                      .Append(bits.Substring(0, 4)).Append(' ').Append(bits.Substring(4, 4)).Append(' ')
                      .Append(bits.Substring(8, 4)).Append(' ').Append(bits.Substring(12, 4)).Append("\n");
                    for (int b = 0; b < 16; b++) if ((t.Raw[w] & (1 << b)) != 0) on.Add(t.Raw.Length > 1 ? (t.Address + w) + "." + b : b.ToString(CultureInfo.InvariantCulture));
                }
                sb.Append(on.Count == 0 ? Lang.T("No bit is on") : Lang.T("Bits at 1: ") + string.Join(", ", on.ToArray())).Append("\n");
            }
            sb.Append("Hex: ").Append(t.RawText);
            if (t.RespMs >= 0) sb.Append(Lang.T("  ·  response in ")).Append(t.RespMs).Append(" ms");
            return sb.ToString();
        }

        // ---------- files dropped on the window / opened by double-click ----------

        void SetupDragDrop()
        {
            AllowDrop = true;
            DragEnter += (s, e) =>
            {
                var f = DroppedFile(e.Data);
                e.Effect = f != null ? DragDropEffects.Copy : DragDropEffects.None;
            };
            DragDrop += (s, e) =>
            {
                var f = DroppedFile(e.Data);
                if (f != null) BeginInvoke((Action)(() => OpenAnyFile(f)));
            };
        }

        static string DroppedFile(IDataObject data)
        {
            try
            {
                var files = data.GetData(DataFormats.FileDrop) as string[];
                if (files == null || files.Length != 1) return null;
                var ext = Path.GetExtension(files[0]).ToLowerInvariant();
                return ext == ".mbl" || ext == ".csv" || ext == ".txt" ? files[0] : null;
            }
            catch { return null; }
        }

        public void OpenAnyFile(string path)
        {
            if (!File.Exists(path)) return;
            tabs.SelectedIndex = 0;
            var ext = Path.GetExtension(path).ToLowerInvariant();
            if (ext == ".mbl") OpenListFile(path);
            else ImportFile(path);
        }
    }
}
