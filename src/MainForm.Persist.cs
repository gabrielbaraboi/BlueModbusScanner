using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using System.Windows.Forms;

namespace ModbusScanner
{
    // Salvarea automată și „lista s-a schimbat”.
    // - Orice schimbare a listei trece prin PushUndoStep (editare, meniu, import, șablon) sau prin Anulează / Refă;
    //   amândouă cheamă ListChanged(), singurul semnal de schimbare. Lista se salvează singură la 2 s după ultima schimbare.
    // - Setările se verifică la 30 s și se scriu doar dacă s-au schimbat.
    // - Toate se scriu prin SafeFile (fișier .tmp + înlocuire + copie de rezervă).
    // - Fereastra 1 primește fișierele deschise cu dublu-click cât rulează (SingleInstance).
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

            if (Program.Window == 1) { var q = SingleInstance.QueryMessage; }   // înregistrează mesajul înainte să vină
            Resize += (s, e) => { if (WindowState != FormWindowState.Minimized) restoreState = WindowState; };
            EnabledChanged += (s, e) => { if (Enabled && pendingOpen.Count > 0) BeginInvoke((Action)ProcessPendingOpen); };
        }

        // semnalul unic „lista s-a schimbat” (se cheamă și înaintea schimbării: tot ce urmează rulează după ea)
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
            catch { }   // se reîncearcă la următoarea schimbare și la închidere
        }

        // ---------- un fișier deschis cu dublu-click cât programul rulează ----------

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
            if (!Enabled) return;   // e deschisă o fereastră de dialog: fișierul se deschide după ce o închizi
            var files = pendingOpen.ToArray();
            pendingOpen.Clear();
            foreach (var f in files) OpenAnyFile(f);
        }
    }
}
