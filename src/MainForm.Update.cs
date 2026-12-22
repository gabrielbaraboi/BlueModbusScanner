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
    // 1.19: “New version” – the button in the status bar, the daily check and the update window.
    // Nothing installs by itself: the download starts only from the button.
    public partial class MainForm
    {
        internal static bool AutoUpdate = true;   // tests turn it off
        UpdateInfo update; ToolStripButton stUpdate; System.Windows.Forms.Timer updTimer;
        string updLast = "", updSkip = ""; bool updBusy; internal bool AfterUpdate;

        static string UpdateCache { get { return Path.Combine(Program.DataDir, "actualizare.txt"); } }

        void SetupUpdate()
        {
            stUpdate = new ToolStripButton { Visible = false, DisplayStyle = ToolStripItemDisplayStyle.Text, Font = new Font("Segoe UI", 9.5f, FontStyle.Bold), ForeColor = Ui.Accent, Margin = new Padding(6, 2, 6, 0) };
            stUpdate.Click += (s, e) => ShowUpdate(this);
            statusBar.Items.Insert(statusBar.Items.IndexOf(stHistory), stUpdate);
            if (Program.Window != 1) return;   // extra windows do not check too
            // what was found last time stays visible without internet too
            try { if (Updater.Auto && File.Exists(UpdateCache)) SetUpdate(UpdateInfo.Parse(File.ReadAllText(UpdateCache, Encoding.UTF8)), false); } catch { }
            updTimer = new System.Windows.Forms.Timer { Interval = 8000 };   // first the application starts, then it checks
            updTimer.Tick += (s, e) => { updTimer.Interval = 6 * 3600 * 1000; DailyCheck(); };
            Shown += (s, e) =>
            {
                if (AutoUpdate) updTimer.Start();
                if (AfterUpdate) Notify(Lang.T("The application is now at version ") + AboutForm.VersionText + ".");
            };
            FormClosed += (s, e) => updTimer.Stop();
        }

        static string Today { get { return DateTime.Now.ToString("yyyy-MM-dd"); } }

        void DailyCheck() { if (Updater.Auto && updLast != Today) CheckUpdate(null); }

        // say: where to write the result of a check requested by the user; null = silent check
        internal void CheckUpdate(Action<string, bool, UpdateInfo> say)
        {
            if (updBusy) { if (say != null) say(Lang.T("Already checking…"), true, null); return; }
            updBusy = true;
            if (say != null) say(Lang.T("Searching…"), true, null);
            ThreadPool.QueueUserWorkItem(x =>
            {
                UpdateInfo u = null; string err = null;
                try { u = Updater.Fetch(); if (u == null) err = Lang.T("no version has been published yet"); }
                catch (Exception ex) { err = Updater.Explain(ex); }
                try
                {
                    BeginInvoke((Action)(() =>
                    {
                        updBusy = false;
                        if (u != null)
                        {
                            updLast = Today;
                            try { SafeFile.WriteAllText(UpdateCache, u.Text, new UTF8Encoding(true)); } catch { }
                            SetUpdate(u, say != null);
                        }
                        if (say == null) return;   // no internet on site is normal: do not disturb
                        if (err != null) say(Lang.T("Cannot check for new versions: ") + err + ".", false, null);
                        else if (u.Ver > Updater.Current) say(Lang.T("Version ") + u.VerText + Lang.T(" is available."), true, u);
                        else say(Lang.T("You have the latest version (") + AboutForm.VersionText + ").", true, null);
                    }));
                }
                catch { }   // the window closed meanwhile
            });
        }

        // the button in the status bar
        void SetUpdate(UpdateInfo u, bool evenSkipped)
        {
            update = u != null && u.Ver > Updater.Current ? u : null;
            bool show = update != null && (evenSkipped || update.VerText != updSkip);
            if (update != null) { stUpdate.Text = Lang.T("New version: ") + update.VerText; stUpdate.ToolTipText = Lang.T("You have ") + AboutForm.VersionText + Lang.T(". Click: what is new and how to install it."); }
            stUpdate.Visible = show;
        }

        void SkipUpdate() { if (update == null) return; updSkip = update.VerText; stUpdate.Visible = false; SaveSettings(); }

        void CheckUpdateFromMenu()
        {
            CheckUpdate((t, ok, u) => { Notify(t, ok ? Lv.Info : Lv.Warn, false); if (u != null) ShowUpdate(this); });
        }

        internal void ShowUpdate(IWin32Window owner)
        {
            if (update == null) return;
            using (var f = new UpdateForm(this, update)) f.ShowDialog(owner);
        }

        // same list and settings, new process
        internal void RestartApp()
        {
            var run = RunningNow();
            if (run.Length > 0 && Ui.Ask(this, Lang.T("Restart"), Lang.T("Now running: ##restart") + run + Lang.T(". It stops at the restart. Continue?"), "", 1, Lang.T("Restart"), Lang.T("Cancel")) != 0) return;
            SaveSettings(); SaveAutoList();
            try { Updater.Restart(); } catch (Exception ex) { Notify(Lang.T("Cannot restart: ") + ex.Message, Lv.Error); return; }
            BeginInvoke((Action)Close);
        }

        // what stops at a restart
        string RunningNow()
        {
            var l = new List<string>();
            if (poller.Running) l.Add(Lang.T("reading")); if (logWriter != null) l.Add(Lang.T("CSV logging##2"));
            if (slave != null) l.Add(Lang.T("the Slave simulator")); if (termLink != null) l.Add(Lang.T("the Terminal"));
            return string.Join(", ", l.ToArray());
        }

        void SaveUpdateSettings(Dictionary<string, string> d) { d["upd.auto"] = Updater.Auto ? "1" : "0"; d["upd.last"] = updLast; d["upd.skip"] = updSkip; }

        void LoadUpdateSettings(Dictionary<string, string> d)
        {
            string v;
            if (d.TryGetValue("upd.auto", out v)) Updater.Auto = v != "0";
            if (d.TryGetValue("upd.last", out v)) updLast = v;
            if (d.TryGetValue("upd.skip", out v)) updSkip = v;
        }

        internal class UpdateForm : AppForm
        {
            readonly MainForm main; readonly UpdateInfo u; readonly bool installed = Updater.Installed;
            internal readonly Button bGo, bLater, bSkip; readonly ProgressBar pb; internal readonly Label lInfo;
            volatile bool stop; internal bool Busy;

            public UpdateForm(MainForm main, UpdateInfo u)
            {
                this.main = main; this.u = u;
                Text = Lang.T("Update"); Font = new Font("Segoe UI", 9.5f); AutoScaleMode = AutoScaleMode.Dpi;
                FormBorderStyle = FormBorderStyle.FixedDialog; StartPosition = FormStartPosition.CenterParent; ShowInTaskbar = false; MinimizeBox = MaximizeBox = false;
                int w = 560;
                var t = new TableLayoutPanel { ColumnCount = 1, AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink, Padding = new Padding(16, 14, 16, 12) };
                t.Controls.Add(new Label { AutoSize = true, Font = new Font("Segoe UI", 13f, FontStyle.Bold), Margin = new Padding(0, 0, 0, 2), Text = Lang.T("Version ") + u.VerText + Lang.T(" is available") });
                t.Controls.Add(new Label { AutoSize = true, ForeColor = Ui.Muted, Margin = new Padding(1, 0, 0, 10),
                    Text = Lang.T("You have ") + AboutForm.VersionText + (u.Date.Length > 0 ? Lang.T("  ·  published on ") + u.Date : "") + "  ·  " + Updater.SizeText(Updater.Needed(u, installed)) });
                var sb = new StringBuilder(); foreach (var n in u.News) sb.Append("• ").Append(n).Append("\r\n");
                t.Controls.Add(new TextBox { Multiline = true, AutoSize = false, ReadOnly = true, ScrollBars = ScrollBars.Vertical, Size = new Size(w, 190), BackColor = Color.White, Margin = new Padding(0, 0, 0, 8), TabStop = false,
                    Text = sb.Length > 0 ? sb.ToString().TrimEnd() : Lang.T("What is new is on the version page.") });
                var run = main.RunningNow();
                lInfo = new Label { AutoSize = false, Size = new Size(w, 42), Margin = new Padding(0, 0, 0, 4) };
                Say(Lang.T("The application closes, updates and starts again. The list and settings are kept.") + (run.Length > 0 ? Lang.T(" Now running: ") + run + Lang.T("; it will stop.") : ""), run.Length > 0 ? Ui.Warn : Ui.Muted);
                t.Controls.Add(lInfo);
                pb = new ProgressBar { Width = w, Height = 10, Maximum = 1000, Margin = new Padding(0, 0, 0, 10), Visible = false };
                t.Controls.Add(pb);
                var btns = new FlowLayoutPanel { AutoSize = true, WrapContents = false, Margin = new Padding(0) };
                bGo = new Button { Text = Lang.T("Install and restart"), AutoSize = true };
                bLater = new Button { Text = Lang.T("Later"), AutoSize = true };
                bSkip = new Button { Text = Lang.T("Skip this version"), AutoSize = true };
                var link = new LinkLabel { Text = Lang.T("Version page"), AutoSize = true, Margin = new Padding(12, 8, 0, 0) };
                bGo.Click += (s, e) => Go();
                bLater.Click += (s, e) => { if (Busy) stop = true; else Close(); };
                bSkip.Click += (s, e) => { main.SkipUpdate(); Close(); };
                link.LinkClicked += (s, e) => { try { Process.Start(Updater.PageOf(u)); } catch (Exception ex) { Say(ex.Message, Ui.Err); } };
                btns.Controls.Add(bGo); btns.Controls.Add(bLater); btns.Controls.Add(bSkip); btns.Controls.Add(link);
                t.Controls.Add(btns);
                Controls.Add(t);
                AcceptButton = bGo; CancelButton = bLater;
                Ui.Fit(this, t);
                Theme.MarkPrimary(bGo, Theme.Go);
                FormClosing += (s, e) => { if (Busy) { stop = true; e.Cancel = true; } };
            }

            void Say(string text, Color c) { lInfo.Text = text; lInfo.ForeColor = c; }

            void SetBusy(bool on)
            {
                Busy = on; pb.Visible = on; bGo.Enabled = bSkip.Enabled = !on; bLater.Text = on ? Lang.T("Stop") : Lang.T("Later");
            }

            internal void Go()
            {
                if (Busy) return;
                int others = Updater.OtherWindows();
                if (others > 0) { Say(Lang.T("Still open: ") + (others == 1 ? Lang.T("one other window") : Lang.T("##2") + others + Lang.T(" other windows")) + Lang.T(" of BlueModbus Scanner. Close ") + (others == 1 ? Lang.T("it##2") : Lang.T("them##2")) + Lang.T(" and press again."), Ui.Warn); return; }
                stop = false; SetBusy(true); pb.Value = 0; Say(Lang.T("Downloading…"), Ui.Muted);
                ThreadPool.QueueUserWorkItem(x =>
                {
                    string err = null; int last = -1;
                    try
                    {
                        Updater.Download(u, Updater.Needed(u, installed), Updater.TempDir, p =>
                        {
                            int v = (int)(Math.Min(1, p) * 1000);
                            if (v / 5 != last / 5 || v == 1000) { last = v; Post(() => { pb.Value = v; Say(Lang.T("Downloading… ") + v / 10 + " %", Ui.Muted); }); }
                            return !stop;
                        });
                    }
                    catch (Exception ex) { err = stop ? "" : Updater.Explain(ex); }
                    Post(() => Finish(err));
                });
            }

            void Post(Action a) { try { if (IsHandleCreated) BeginInvoke(a); } catch { } }

            void Finish(string err)
            {
                if (err == null)
                    try
                    {
                        main.SaveSettings(); main.SaveAutoList();   // before anything else
                        Updater.Apply(u, Updater.TempDir, installed);
                    }
                    catch (Exception ex) { err = ex.Message; }
                SetBusy(false);
                if (err == null) { Close(); main.BeginInvoke((Action)main.Close); return; }
                if (err.Length == 0) { Say(Lang.T("Stopped. Nothing changed."), Ui.Muted); return; }
                Say(Lang.T("The update was not done: ") + err + Lang.T(". The current version keeps working."), Ui.Err);
                bGo.Text = Lang.T("Try again");
            }
        }
    }
}
