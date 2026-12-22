using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using System.Windows.Forms;

namespace ModbusScanner
{
    // Automatic saving and “the list changed”.
    // - Any change of the list goes through PushUndoStep (editing, menu, import, template) or through Undo / Redo;
    //   both call ListChanged(), the only change signal. The list is saved automatically 2 s after the last change.
    // - Settings are checked every 30 s and written only if they changed.
    // - Everything is written through SafeFile (.tmp file + replace + backup copy).
    // - Window 1 receives the files opened by double-click while it runs (SingleInstance).
    public partial class MainForm
    {
        System.Windows.Forms.Timer listSaveTimer, settingsSaveTimer;
        string lastListText, lastSettingsText, lastSlaveText;
        bool listChangePosted;
        readonly List<string> pendingOpen = new List<string>();
        FormWindowState restoreState = FormWindowState.Normal;

        string FileWithSuffix(string name, string ext) { return Path.Combine(Program.DataDir, name + Program.WindowSuffix + ext); }

        void InitAutoSave()
        {
            listSaveTimer = new System.Windows.Forms.Timer { Interval = 2000 };
            listSaveTimer.Tick += (s, e) => { listSaveTimer.Stop(); SaveAutoList(); };
            settingsSaveTimer = new System.Windows.Forms.Timer { Interval = 30000 };
            settingsSaveTimer.Tick += (s, e) => SaveSettings();
            settingsSaveTimer.Start();

            if (Program.Window == 1) { var q = SingleInstance.QueryMessage; }   // registers the message before it arrives
            Resize += (s, e) => { if (WindowState != FormWindowState.Minimized) restoreState = WindowState; };
            EnabledChanged += (s, e) => { if (Enabled && pendingOpen.Count > 0) BeginInvoke((Action)ProcessPendingOpen); };
        }

        // the single “list changed” signal (also called before the change: everything that follows runs after it)
        void ListChanged()
        {
            if (listSaveTimer == null) return;
            listSaveTimer.Stop();
            listSaveTimer.Start();
            if (!listChangePosted && IsHandleCreated)
            {
                listChangePosted = true;
                try { BeginInvoke((Action)AfterListChanged); } catch { listChangePosted = false; }
            }
        }

        void AfterListChanged()
        {
            listChangePosted = false;
            UpdateTitle();
        }

        string ListText() { lock (tagsLock) return TagIO.Serialize(tags); }

        void SaveAutoList()
        {
            if (listSaveTimer != null) listSaveTimer.Stop();
            try
            {
                var text = ListText();
                if (text == lastListText) return;
                SafeFile.WriteAllText(AutoListPath, text, new UTF8Encoding(true));
                lastListText = text;
            }
            catch { }   // retried at the next change and on closing
        }

        // ---------- a file opened by double-click while the application runs ----------

        protected override void WndProc(ref Message m)
        {
            string file;
            if (SingleInstance.Handle(ref m, out file))
            {
                if (file != null)
                {
                    pendingOpen.Add(file);
                    try { BeginInvoke((Action)ProcessPendingOpen); } catch { }
                }
                return;
            }
            base.WndProc(ref m);
        }

        void ProcessPendingOpen()
        {
            if (pendingOpen.Count == 0) return;
            if (WindowState == FormWindowState.Minimized) WindowState = restoreState;
            Activate();
            if (!Enabled) return;   // a dialog window is open: the file opens after you close it
            var files = pendingOpen.ToArray();
            pendingOpen.Clear();
            foreach (var f in files) OpenAnyFile(f);
        }
    }
}
