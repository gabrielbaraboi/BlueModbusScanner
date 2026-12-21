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
    // Citire / scriere: filtru, citire o dată, pauză pe rânduri, bara de jos, starea conexiunii, titlul ferestrei,
    // tooltip cu biții valorii, fișiere trase peste fereastră.
    public partial class MainForm
    {
        TextBox tbFilter;
        CheckBox chkOnlyErr, chkSkipDead;
        Button btnReadOnce;
        System.Windows.Forms.Timer filterTimer;
        int filterTick;

        // ---------- filtru ----------

        bool FilterActive { get { return (snap != null && snapOnlyChanged) || (tbFilter != null && tbFilter.Text.Trim().Length > 0) || (chkOnlyErr != null && chkOnlyErr.Checked); } }

        // fără diacritice, litere mici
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
                + " | 0x" + t.Address.ToString("X4") + " | " + Codec.Name(t.Type) + " | " + t.Unit + " | " + plc + " | " + (t.Paused ? "pauza" : t.Status) + (t.Group.Length > 0 ? " | " + t.Group : "") + (Limits.State(t) != 0 ? " | praguri " + Limits.StateText(t) : ""));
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
                // „id:3” = exact slave ID 3 (nu și 30…39)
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
            // rândul curent nu poate fi ascuns: îl mutăm întâi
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
                    // cu filtru se văd toate potrivirile, și din grupurile strânse; un cap de grup rămâne dacă are ce arăta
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
            // rândurile din grupurile strânse contează ca afișate: doar filtrul scoate din listă
            var words = Norm(tbFilter.Text).Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries);
            foreach (DataGridViewRow r in grid.Rows) { var t = r.Tag as Tag; if (t != null && (!FilterActive || Matches(t, words))) l.Add(t); }
            return l;
        }

        void ScrollToLastVisible()
        {
            for (int i = grid.Rows.Count - 1; i >= 0; i--)
                if (grid.Rows[i].Visible) { try { grid.FirstDisplayedScrollingRowIndex = i; } catch { } return; }
        }

        // ---------- bara de jos ----------

        void UpdateBottomLine()
        {
            if (lblCycle == null) return;
            var parts = new List<string>();
            if (poller.Running) parts.Add("Ciclu: " + lastCycleMs + " ms  •  " + poller.Cycles + " cicluri");
            else if (Connected) parts.Add("Oprit");
            string dead = poller.SkipDead && poller.Busy ? poller.DeadText() : "";
            if (dead.Length > 0) parts.Add("⚠ " + dead);
            if (FilterActive)
            {
                int vis = 0, all = 0;
                foreach (DataGridViewRow r in grid.Rows) if (r.Tag is ModbusScanner.Tag) { all++; if (r.Visible) vis++; }
                parts.Add("Filtru: " + vis + " din " + all + " rânduri");
            }
            int paused = 0;
            lock (tagsLock) foreach (var t in tags) if (t.Paused) paused++;
            if (snap != null) parts.Add(SnapChangedCount() + " schimbate față de " + snapTime.ToString("HH:mm:ss"));
            if (limitsOut > 0) parts.Add("⚠ " + limitsOut + " în afara pragurilor");
            if (paused > 0) parts.Add("⏸ " + paused + " pe pauză");
            var text = string.Join("  •  ", parts.ToArray());
            if (lblCycle.Text != text) lblCycle.Text = text;
            var c = dead.Length > 0 ? Color.FromArgb(176, 82, 0) : Ui.Muted;
            if (lblCycle.ForeColor != c) lblCycle.ForeColor = c;
            // „doar cu erori”: rândurile intră / ies din listă pe măsură ce apar / dispar erorile
            if (chkOnlyErr != null && (chkOnlyErr.Checked || (snap != null && snapOnlyChanged)) && ++filterTick % 4 == 0 && !grid.IsCurrentCellInEditMode) ApplyFilter();
        }

        // ---------- conexiunea: pierdută / revenită ----------

        string connDescription = "";

        void UpdateTitle()
        {
            var t = AboutForm.AppName + " " + AboutForm.VersionText;
            if (Program.Window > 1) t += "  (fereastra " + Program.Window + ")";
            if (currentTemplate.Length > 0) t += "  —  " + currentTemplate + (ListDirty ? " *" : "");
            if (Connected && connDescription.Length > 0) t += "  —  " + connDescription;
            if (ReadOnlyMode) t += "  —  DOAR CITIRE";
            if (Text != t) Text = t;
        }

        // ---------- citire o dată / acum ----------

        void ReadOnce()
        {
            if (!Connected) { Notify("Conectează-te întâi (bara Conexiune de sus).", Lv.Warn, false); return; }
            int n; lock (tagsLock) n = tags.Count;
            if (n == 0) { Notify("Lista e goală – adaugă registre.", Lv.Warn, false); return; }
            poller.IntervalMs = (int)nInterval.Value;
            poller.Group = chkGroup.Checked; poller.MaxRegs = (int)nMaxRegs.Value; poller.MaxGap = (int)nGapRegs.Value;
            poller.SkipDead = chkSkipDead.Checked;
            if (poller.ReadOnce()) Notify(poller.Running ? "Ciclu nou pornit acum." : "Citesc lista o dată…", Lv.Info, false);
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
            Notify("Citesc " + sel.Count + (sel.Count == 1 ? " rând" : " rânduri") + "…", Lv.Info, false);
        }

        void SetPaused(bool on)
        {
            var sel = SelectedTags();
            if (sel.Count == 0) return;
            PushUndo(on ? "Pauză pe " + sel.Count + " rânduri" : "Reia citirea pe " + sel.Count + " rânduri");
            foreach (var t in sel) t.Paused = on;
            RebuildKeepSelection(sel);
            Notify(on ? sel.Count + " rânduri pe pauză – nu se mai citesc (Reia citirea din același meniu)" : "Citirea a fost reluată pentru " + sel.Count + " rânduri");
        }

        // ---------- tooltip pe valoare: biții, hex, durata cererii ----------

        static string ValueTip(Tag t)
        {
            if (t.Raw == null || t.Raw.Length == 0)
                return t.HasValue && AreaInfo.IsBit(t.Area) ? (t.Value != 0 ? "ON (1)" : "OFF (0)") + (t.RespMs >= 0 ? "  ·  răspuns în " + t.RespMs + " ms" : "") : "";
            var sb = new StringBuilder();
            if (t.Raw.Length <= 2)
            {
                // biții în ordinea registrelor citite; pentru 16 biți: 15…0
                var on = new List<string>();
                for (int w = 0; w < t.Raw.Length; w++)
                {
                    var bits = Convert.ToString(t.Raw[w], 2).PadLeft(16, '0');
                    sb.Append(t.Raw.Length > 1 ? "Reg " + (t.Address + w) + "  biții 15…0:  " : "Biții 15…0:  ")
                      .Append(bits.Substring(0, 4)).Append(' ').Append(bits.Substring(4, 4)).Append(' ')
                      .Append(bits.Substring(8, 4)).Append(' ').Append(bits.Substring(12, 4)).Append("\n");
                    for (int b = 0; b < 16; b++) if ((t.Raw[w] & (1 << b)) != 0) on.Add(t.Raw.Length > 1 ? (t.Address + w) + "." + b : b.ToString(CultureInfo.InvariantCulture));
                }
                sb.Append(on.Count == 0 ? "Niciun bit pornit" : "Biți pe 1: " + string.Join(", ", on.ToArray())).Append("\n");
            }
            sb.Append("Hex: ").Append(t.RawText);
            if (t.RespMs >= 0) sb.Append("  ·  răspuns în ").Append(t.RespMs).Append(" ms");
            return sb.ToString();
        }

        // ---------- fișiere trase peste fereastră / deschise cu dublu-click ----------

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
