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

        bool FilterActive { get { return (tbFilter != null && tbFilter.Text.Trim().Length > 0) || (chkOnlyErr != null && chkOnlyErr.Checked); } }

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
                + " | 0x" + t.Address.ToString("X4") + " | " + Codec.Name(t.Type) + " | " + t.Unit + " | " + plc + " | " + (t.Paused ? "pauza" : t.Status));
        }

        bool Matches(Tag t, string[] words)
        {
            if (chkOnlyErr.Checked && !(t.Error && !t.Paused)) return false;
            if (words.Length == 0) return true;
            var h = Haystack(t);
            foreach (var w in words) if (h.IndexOf(w, StringComparison.Ordinal) < 0) return false;
            return true;
        }

        void ApplyFilter()
        {
            if (grid == null || tbFilter == null) return;
            var words = Norm(tbFilter.Text).Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries);
            bool any = FilterActive;
            // rândul curent nu poate fi ascuns: îl mutăm întâi
            var cur = grid.CurrentRow;
            if (cur != null && any && !Matches(cur.Tag as Tag ?? new Tag(), words)) { try { grid.CurrentCell = null; } catch { } }
            fillingGrid = true;
            try
            {
                foreach (DataGridViewRow r in grid.Rows)
                {
                    var t = r.Tag as Tag;
                    bool vis = !any || (t != null && Matches(t, words));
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
            foreach (DataGridViewRow r in grid.Rows) { var t = r.Tag as Tag; if (t != null && r.Visible) l.Add(t); }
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
                int vis = 0, all = grid.Rows.Count;
                foreach (DataGridViewRow r in grid.Rows) if (r.Visible) vis++;
                parts.Add("Filtru: " + vis + " din " + all + " rânduri");
            }
            int paused = 0;
            lock (tagsLock) foreach (var t in tags) if (t.Paused) paused++;
            if (paused > 0) parts.Add("⏸ " + paused + " pe pauză");
            var text = string.Join("  •  ", parts.ToArray());
            if (lblCycle.Text != text) lblCycle.Text = text;
            var c = dead.Length > 0 ? Color.FromArgb(176, 82, 0) : Ui.Muted;
            if (lblCycle.ForeColor != c) lblCycle.ForeColor = c;
            // „doar cu erori”: rândurile intră / ies din listă pe măsură ce apar / dispar erorile
            if (chkOnlyErr != null && chkOnlyErr.Checked && ++filterTick % 4 == 0 && !grid.IsCurrentCellInEditMode) ApplyFilter();
        }

        // ---------- conexiunea: pierdută / revenită ----------

        string connDescription = "";

        void UpdateLinkStatus()
        {
            var c = client;
            if (c == null) return;
            var problem = c.T.LinkProblem;
            if (problem != null)
            {
                var txt = "⚠ " + problem;
                if (lblConn.Text != txt) { lblConn.Text = txt; lblConn.ForeColor = Color.FromArgb(176, 82, 0); }
            }
            else if (c.T.Restored)
            {
                c.T.Restored = false;
                lblConn.Text = "Conectat: " + connDescription; lblConn.ForeColor = Ui.Ok;
                SetHint("Conexiunea a revenit – citirea continuă.");
            }
            else if (lblConn.Text.StartsWith("⚠"))
            {
                lblConn.Text = "Conectat: " + connDescription; lblConn.ForeColor = Ui.Ok;
            }
        }

        void UpdateTitle()
        {
            var t = AboutForm.AppName + " " + AboutForm.VersionText;
            if (Program.Window > 1) t += "  (fereastra " + Program.Window + ")";
            if (currentTemplate.Length > 0) t += "  —  " + currentTemplate;
            if (Connected && connDescription.Length > 0) t += "  —  " + connDescription;
            if (Text != t) Text = t;
        }

        // ---------- citire o dată / acum ----------

        void ReadOnce()
        {
            if (!Connected) { SetHint("Conectează-te întâi.", true); return; }
            int n; lock (tagsLock) n = tags.Count;
            if (n == 0) { SetHint("Lista e goală – adaugă registre.", true); return; }
            poller.IntervalMs = (int)nInterval.Value;
            poller.Group = chkGroup.Checked; poller.MaxRegs = (int)nMaxRegs.Value; poller.MaxGap = (int)nGapRegs.Value;
            poller.SkipDead = chkSkipDead.Checked;
            if (poller.ReadOnce()) SetHint(poller.Running ? "Ciclu nou pornit acum." : "Citesc lista o dată…", true);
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
            SetHint("Citesc " + sel.Count + (sel.Count == 1 ? " rând" : " rânduri") + "…", true);
        }

        void SetPaused(bool on)
        {
            var sel = SelectedTags();
            if (sel.Count == 0) return;
            PushUndo(on ? "Pauză pe " + sel.Count + " rânduri" : "Reia citirea pe " + sel.Count + " rânduri");
            foreach (var t in sel) t.Paused = on;
            RebuildKeepSelection(sel);
            SetHint(on ? sel.Count + " rânduri pe pauză – nu se mai citesc (Reia citirea din același meniu)" : "Citirea a fost reluată pentru " + sel.Count + " rânduri");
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
